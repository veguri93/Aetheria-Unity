using System;
using System.IO;
using System.Linq;
using System.Security.Authentication;
using System.Threading;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class LoginManager : MonoBehaviour
{
    public static LoginManager Instance { get; private set; }

    [SerializeField] private TMP_InputField usernameInput;
    [SerializeField] private TMP_InputField passwordInput;
    [SerializeField] private bool useLegacyGameServerLogin;
    [Tooltip("GameServer player TLS public certificate in DER format, imported as a .bytes TextAsset.")]
    [SerializeField] private TextAsset gameServerPlayerCertificate;
    [SerializeField, Tooltip("Disable only when connecting to pre-122 GameServers.")]
    private bool potionSync = true;
    [SerializeField, Tooltip("Requires GameServer support for 126 and 130. Disable for older servers.")]
    private bool monsterSync = true;
    [SerializeField, Tooltip("Disable for servers without public metadata (136-138).")]
    private bool requestMetadata = true;
    [SerializeField, Tooltip("Disable for servers without character views (139-141).")]
    private bool requestViews = true;
    [SerializeField, Tooltip("Enable only on servers supporting Phase 11 training (142-145).")]
    private bool requestTraining = true;
    [SerializeField, Tooltip("Enable only for Phase 13 combat servers (146-149).")]
    private bool requestCombatPresentation = true;
    [SerializeField, Tooltip("Enable only on servers supporting owned entity packets 133-135.")]
    private bool requestOwnedEntities = true;
    [SerializeField, Tooltip("Disable for pre-Phase 16 servers. Requires 133 and 146.")]
    private bool requestEngineering = true;
    [SerializeField, Tooltip("Enable for servers supporting projectile packets 157/158. Requires 146.")]
    private bool requestProjectiles;
    private bool Engineering => requestEngineering && requestOwnedEntities && requestCombatPresentation;
    private PublicMetadata metadata;
    private CharacterCatalog Catalog => metadata?.Active;
    public bool UseLegacyGameServerLogin => useLegacyGameServerLogin;

    private Button loginButton;
    [Header("Full-screen splash art (optional overrides)")]
    [SerializeField] private Texture2D loginArtwork;
    [SerializeField] private Texture2D serverArtwork;
    [SerializeField] private Texture2D characterArtwork;
    [SerializeField] private CharacterSelectionPreview.Variant[] previewModels;
    private CharacterSelectionPreview preview;
    private TMP_Text classPath;
    private CharacterSummary[] roster;
    private CanvasGroup creationForm;
    private Button createCharacterButton;
    private RawImage backdrop;
    private AspectRatioFitter artFit;
    private RectTransform form;
    private Font headingFont;
    private static readonly Color Gold = new Color(.80f, .65f, .37f);
    private static readonly Color Ivory = new Color(.96f, .92f, .83f);
    private TMP_Text feedback;
    private CancellationTokenSource pending;
    private GameObject listPanel;
    private Image selectedRow;
    private LoginWorld selectedWorld;
    private Button enterButton;
    private TMP_Text selectionStatus;
    private SecureTlsConnection loginSession;
    private SecureTlsConnection admittedSession;
    private TaskCompletionSource<(CharacterSummary selection, CharacterDraft draft)> characterChoice;
    private CharacterSummary highlightedCharacter;
    private TaskCompletionSource<bool> enterRequested;
    private static string disconnectMessage;

    internal static void SetDisconnectMessage(string message) => disconnectMessage = message;
    public ushort? SelectedWorldId { get; private set; }

    private void Awake()
    {
        Instance = this;
        loginButton = GetComponentInChildren<Button>(true);
        passwordInput.contentType = TMP_InputField.ContentType.Password;
        BuildLoginScreen();
        feedback = Label("Login status", form, disconnectMessage ?? "", 20);
        disconnectMessage = null;
        Place(feedback.rectTransform, 0, -180, 460, 66);
    }

    private void BuildLoginScreen()
    {
        var root = (RectTransform)transform;
        Stretch(root);
        root.SetAsLastSibling();
        var backing = GetComponent<Image>();
        backing.sprite = null;
        backing.color = new Color(.04f, .055f, .065f);
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.overrideSorting = true;
        canvas.sortingOrder = 30000;
        gameObject.AddComponent<GraphicRaycaster>();
        var art = Rect("Splash artwork", root);
        backdrop = art.gameObject.AddComponent<RawImage>();
        backdrop.raycastTarget = false;
        artFit = art.gameObject.AddComponent<AspectRatioFitter>();
        artFit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
        SetArtwork(loginArtwork, "Login");
        headingFont = Font.CreateDynamicFontFromOSFont(new[] { "Georgia", "Times New Roman", "Liberation Serif", "serif" }, 70);
        form = FramedPanel("Account", "Aetheia");
        StyleInput(usernameInput, "Username", 78);
        StyleInput(passwordInput, "Password", -26);
        var login = (RectTransform)loginButton.transform;
        login.SetParent(form, false);
        Place(login, 0, -105, 460, 55);
        StyleButton(loginButton, true);
        var caption = loginButton.GetComponentInChildren<TMP_Text>();
        caption.text = "Log In";
        caption.fontSize = 23;
        caption.color = Ivory;
        passwordInput.onSubmit.AddListener(_ => Login());
    }

    private void SetArtwork(Texture2D texture, string resource)
    {
        backdrop.texture = texture != null ? texture : Resources.Load<Texture2D>("Prelude/" + resource);
        backdrop.enabled = backdrop.texture != null;
        if (backdrop.enabled) artFit.aspectRatio = (float)backdrop.texture.width / backdrop.texture.height;
    }

    private RectTransform FramedPanel(string name, string heading)
    {
        var panel = Rect(name, transform);
        panel.anchorMin = panel.anchorMax = new Vector2(.055f, .5f);
        panel.pivot = new Vector2(0, .5f);
        panel.sizeDelta = new Vector2(560, 600);
        panel.gameObject.AddComponent<Image>().color = new Color(.043f, .067f, .075f, .94f);
        var border = panel.gameObject.AddComponent<Outline>();
        border.effectColor = new Color(.65f, .50f, .28f, .88f);
        border.effectDistance = new Vector2(1, 1);
        var title = Rect("Heading", panel);
        Place(title, 0, 195, 524, 88);
        var type = title.gameObject.AddComponent<Text>();
        type.font = headingFont != null ? headingFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        type.fontSize = heading == "Aetheia" ? 70 : 46;
        type.alignment = TextAnchor.MiddleCenter;
        type.color = Ivory;
        type.text = heading;
        type.raycastTarget = false;
        foreach (float y in new[] { 140f, -247f })
        {
            var rule = Rect("Gilt rule", panel);
            Place(rule, 0, y, 460, 1);
            rule.gameObject.AddComponent<Image>().color = Gold;
            var seal = Rect("Lozenge", panel);
            Place(seal, 0, y, 8, 8);
            seal.localRotation = Quaternion.Euler(0, 0, 45);
            seal.gameObject.AddComponent<Image>().color = Gold;
        }
        return panel;
    }

    private void StyleInput(TMP_InputField field, string title, float y)
    {
        var rect = (RectTransform)field.transform;
        rect.SetParent(form, false);
        Place(rect, 0, y - 25, 460, 50);
        var label = Label(title, form, title, 20);
        label.color = Gold;
        label.alignment = TextAlignmentOptions.MidlineLeft;
        Place(label.rectTransform, 0, y + 20, 460, 32);
        var face = field.GetComponent<Image>();
        face.sprite = null;
        face.color = new Color(.13f, .17f, .18f);
        field.textComponent.fontSize = 23;
        field.textComponent.color = Ivory;
        if (field.placeholder is TMP_Text placeholder) placeholder.text = "";
        field.customCaretColor = true;
        field.caretColor = Ivory;
    }

    private static void StyleButton(Button button, bool primary)
    {
        var face = button.GetComponent<Image>();
        face.sprite = null;
        face.color = primary ? new Color(.46f, .32f, .16f) : RowColor;
        var colors = button.colors;
        colors.highlightedColor = colors.selectedColor = new Color(1.25f, 1.20f, 1.12f);
        colors.disabledColor = new Color(.60f, .60f, .60f, .7f);
        button.colors = colors;
        var edge = button.gameObject.AddComponent<Outline>();
        edge.effectColor = primary ? Gold : new Color(.44f, .42f, .33f);
        edge.effectDistance = Vector2.one;
    }

    public async void Login()
    {
        if (pending != null || listPanel != null) return;
        string username = usernameInput.text.Trim();
        string password = passwordInput.text;
        if (username.Length == 0 || string.IsNullOrWhiteSpace(password))
        {
            feedback.text = "Enter your username and password.";
            return;
        }
        if (useLegacyGameServerLogin)
        {
            GameServerConnection.Instance?.SendLogin(username, password);
            return;
        }

        using var attempt = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        pending = attempt;
        SecureTlsConnection session = null;
        loginButton.interactable = false;
        feedback.text = "Signing in…";
        try
        {
            session = await SecureLoginClient.ConnectAsync(attempt.Token);
            LoginWorld[] worlds;
            using (attempt.Token.Register(session.Dispose))
                worlds = await SecureLoginClient.ExchangeAsync(session.Stream, username, password, attempt.Token);
            if (pending != attempt) return;
            attempt.Token.ThrowIfCancellationRequested();
            passwordInput.text = "";
            ShowWorlds(worlds);
            loginSession = session;
            session = null;
        }
        catch (Exception ex)
        {
            if (pending != attempt) return;
            if (attempt.IsCancellationRequested) feedback.text = "Login timed out. Try again.";
            else if (ex is LoginRejectedException || ex is InvalidDataException) feedback.text = ex.Message;
            else if (ex is ArgumentException) feedback.text = "Check your username and password length and characters.";
            else if (ex is AuthenticationException) feedback.text = "Could not verify the LoginServer TLS connection.";
            else feedback.text = "Could not reach LoginServer. Try again.";
        }
        finally
        {
            session?.Dispose();
            if (pending == attempt)
            {
                pending = null;
                loginButton.interactable = true;
            }
        }
    }

    private void ShowWorlds(LoginWorld[] worlds)
    {
        SetFormVisible(false);
        SetArtwork(serverArtwork, "Worlds");
        var panel = SelectionPanel("Select a Server", worlds.Length, 54, out var viewport, out var content);
        if (worlds.Length == 0)
            Stretch(Label("Empty list", viewport, "No servers available.", 17).rectTransform);
        for (int i = 0; i < worlds.Length; i++)
        {
            var world = worlds[i];
            var button = SelectionRow(content, "Server " + world.Id, i, 54, out var row, out var background);
            button.onClick.AddListener(() =>
            {
                if (pending != null || admittedSession != null) return;
                if (selectedRow != null) selectedRow.color = RowColor;
                selectedRow = background;
                selectedRow.color = new Color(.43f, .33f, .16f);
                SelectedWorldId = world.Id;
                selectedWorld = world;
                enterButton.interactable = world.Status == "Online";
                selectionStatus.text = enterButton.interactable ? "" : "Entry requires an Online server.";
            });
            Column(row, "Name", world.Name, 0, .51f);
            Column(row, "Status", world.Status, .51f, .73f);
            Column(row, "Population", $"{world.Players}/{world.Capacity}", .73f, 1);
        }
        enterButton = ActionButton(panel, "Enter Server", 85);
        enterButton.interactable = false;
        enterButton.onClick.AddListener(EnterServer);
        ActionButton(panel, "Back", -153).onClick.AddListener(CloseList);
    }

    private RectTransform SelectionPanel(string title, int count, int rowHeight,
        out RectTransform viewport, out RectTransform content)
    {
        var panel = FramedPanel(title, title);
        listPanel = panel.gameObject;

        viewport = Rect("List", panel);
        Place(viewport, 0, 6, 468, 226);
        viewport.gameObject.AddComponent<Image>().color = new Color(.055f, .083f, .086f);
        viewport.gameObject.AddComponent<RectMask2D>();
        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.horizontal = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 32;
        scroll.viewport = viewport;
        content = Rect("Rows", viewport);
        content.anchorMin = new Vector2(0, 1);
        content.anchorMax = Vector2.one;
        content.pivot = new Vector2(.5f, 1);
        content.sizeDelta = new Vector2(0, count * rowHeight);
        scroll.content = content;
        selectionStatus = Label("Selection status", panel, "", 19);
        Place(selectionStatus.rectTransform, 0, -145, 464, 68);
        return panel;
    }

    private static Button SelectionRow(RectTransform content, string name, int index, int height,
        out RectTransform row, out Image background)
    {
        row = Rect(name, content);
        row.anchorMin = new Vector2(0, 1);
        row.anchorMax = Vector2.one;
        row.pivot = new Vector2(.5f, 1);
        row.sizeDelta = new Vector2(0, height - 2);
        row.anchoredPosition = new Vector2(0, -height * index);
        background = row.gameObject.AddComponent<Image>();
        background.color = RowColor;
        var button = row.gameObject.AddComponent<Button>();
        button.targetGraphic = background;
        return button;
    }

    private Button ActionButton(RectTransform parent, string caption, float x)
    {
        var rect = Rect(caption, parent);
        Place(rect, x, -209, x > 0 ? 290 : 154, 52);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = RowColor;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        StyleButton(button, x > 0);
        Stretch(Label("Caption", rect, caption, 22).rectTransform);
        return button;
    }

    private async void EnterServer()
    {
        if (pending != null || loginSession == null || admittedSession != null || selectedWorld?.Status != "Online") return;
        if (gameServerPlayerCertificate == null)
        {
            selectionStatus.text = "Configure the GameServer player TLS certificate in LoginManager.";
            return;
        }

        // Bound the entire exchange from before ticket issuance to below its 30-second lifetime.
        using var attempt = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        pending = attempt;
        enterButton.interactable = false;
        selectionStatus.text = "Requesting entry to " + selectedWorld.Name + "…";
        SecureTlsConnection game = null;
        try
        {
            game = await SecureWorldHandoff.EnterAsync(loginSession, selectedWorld, gameServerPlayerCertificate.bytes, attempt.Token);
            if (pending != attempt) return;
            attempt.Token.ThrowIfCancellationRequested();
            loginSession.Dispose();
            loginSession = null;
            selectionStatus.text = "Connected to " + selectedWorld.Name + " — Authentication successful";
            admittedSession = game;
            game = null;
            RunCharacterSelection(admittedSession);
        }
        catch (Exception ex)
        {
            if (pending != attempt) return;
            string message;
            if (attempt.IsCancellationRequested) message = "Server entry timed out. Sign in again.";
            else if (ex is LoginRejectedException || ex is InvalidDataException) message = ex.Message;
            else if (ex is AuthenticationException) message = "GameServer TLS certificate verification failed.";
            else message = "Server connection lost or unavailable. Sign in again.";
            CloseList();
            feedback.text = message;
        }
        finally
        {
            game?.Dispose();
            if (pending == attempt) pending = null;
        }
    }

    // This workflow owns every GameServer read from packet 105 onward.
    private async void RunCharacterSelection(SecureTlsConnection session)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        using var cancelSocket = deadline.Token.Register(session.Dispose);
        try
        {
            PublicMetadata snapshot = null;
            if (requestMetadata)
            {
                string path = Path.Combine(Application.persistentDataPath,
                    PublicMetadata.CacheName(gameServerPlayerCertificate.bytes, selectedWorld.Id, Engineering ? (byte)16 : (byte)1));
                deadline.CancelAfter(TimeSpan.FromSeconds(15));
                snapshot = await PublicMetadata.Fetch(session.Stream, path, deadline.Token, Engineering ? (byte)16 : (byte)1);
                if (admittedSession != session) return;
                deadline.Token.ThrowIfCancellationRequested();
                deadline.CancelAfter(TimeSpan.FromSeconds(20));
            }
            metadata = snapshot;
            var budget = new SelectionBudget(new EntryCapabilities(potionSync, monsterSync, skillPoints: true,
                views: requestViews && (!requestMetadata || snapshot != null),
                training: requestTraining && (!requestMetadata || snapshot != null),
                presentation: requestCombatPresentation, units: requestOwnedEntities, engineering: Engineering && (!requestMetadata || snapshot?.Schema==16),
                projectiles: requestProjectiles), Catalog);
            var characters = await SecureCharacterClient.ListAsync(session.Stream, deadline.Token, budget);
            if (admittedSession != session) return;
            deadline.CancelAfter(Timeout.Infinite);
            ShowCharacters(characters);
            while (admittedSession == session)
            {
                if (!budget.CanSelect || (!budget.CanCreate && roster.Length == 0))
                    throw new LoginRejectedException("Character request limit reached. Please sign in again.");
                if (createCharacterButton) createCharacterButton.interactable = budget.CanCreate && Catalog?.Choices.Count > 0;
                var choice = new TaskCompletionSource<(CharacterSummary selection, CharacterDraft draft)>(
                    TaskCreationOptions.RunContinuationsAsynchronously);
                characterChoice = choice;
                var (result, refreshed) = await SecureCharacterClient.RunTurnAsync(
                    session.Stream, choice.Task, deadline, session.Dispose, budget);
                if (admittedSession != session) return;
                characterChoice = null;
                var (selection, draft) = await choice.Task;
                if (draft != null)
                {
                    if (result == 0)
                    {
                        ShowCharacters(refreshed, draft.Name);
                        selectionStatus.text = highlightedCharacter == null
                            ? "Character created. The new entry is missing from the roster."
                            : highlightedCharacter.Name + " created.";
                    }
                    else
                    {
                        string failure = SecureCharacterClient.CreationFailure(result);
                        if (result == 8) throw new LoginRejectedException(failure);
                        if (!budget.CanCreate)
                        {
                            ShowCharacters(roster);
                            failure += " Sign in again to create another character.";
                        }
                        else creationForm.interactable = true;
                        selectionStatus.text = failure;
                    }
                }
                else if (result == 0)
                {
                    await OfferWorldEntry(session, selection, deadline, budget.Capabilities);
                    return;
                }
                else
                {
                    selectionStatus.text = "GameServer declined this character. Choose again.";
                    enterButton.interactable = true;
                }
            }
        }
        catch (Exception ex)
        {
            if (admittedSession != session) return;
            string message = deadline.IsCancellationRequested ? "GameServer request timed out. Sign in again."
                : ex is LoginRejectedException ? ex.Message
                : ex is InvalidDataException || ex is System.Text.DecoderFallbackException ? "Invalid GameServer response. Sign in again."
                : "GameServer session ended. Sign in again.";
            if (creationForm && !creationForm.interactable)
                message += " Check your roster before creating again.";
            CloseList();
            feedback.text = message;
        }
    }

    private async Task OfferWorldEntry(SecureTlsConnection session, CharacterSummary character, CancellationTokenSource deadline,
        EntryCapabilities capabilities)
    {
        var gameplay = GameServerConnection.Instance;
        if (gameplay == null) throw new InvalidOperationException("Missing gameplay connection.");
        var request = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        enterRequested = request;
        selectionStatus.text = character.Name + " selected.";
        enterButton.GetComponentInChildren<TMP_Text>().text = "Enter World";
        enterButton.onClick.RemoveAllListeners();
        enterButton.onClick.AddListener(() =>
        {
            if (admittedSession != session || enterRequested != request || !request.TrySetResult(true)) return;
            enterButton.interactable = false;
            selectionStatus.text = "Entering the world…";
        });
        enterButton.interactable = true;

        // Packet 109 has been fully consumed. This reader stays with the stream through gameplay.
        var channel = new GameplayChannel(session.Stream, session);
        var first = channel.Reader.ReadPacketAsync();
        bool transferred = false;
        try
        {
            await Task.WhenAny(first, request.Task);
            if (admittedSession != session) return;
            if (first.IsCompleted)
            {
                await first;
                throw new InvalidDataException("Unexpected packet before world entry.");
            }
            await request.Task;
            deadline.CancelAfter(TimeSpan.FromSeconds(30));
            var initial = await channel.EnterAsync(first, deadline.Token, capabilities);
            if (admittedSession != session) return;
            deadline.CancelAfter(Timeout.Infinite);
            deadline.Token.ThrowIfCancellationRequested();
            gameplay.InstallSecure(channel, initial, character, metadata,requestMetadata);
            transferred = true;
            admittedSession = null;
            OnLoginSuccessful();
            gameplay.ReceiveGameplay(channel);
        }
        finally
        {
            if (enterRequested == request) enterRequested = null;
            if (!transferred)
            {
                channel.Dispose();
                try { await first; } catch { /* Entry reports the original error. */ }
            }
        }
    }

    private void ShowCharacters(CharacterSummary[] characters, string preferredName = null)
    {
        roster = characters;
        creationForm = null;
        highlightedCharacter = null;
        listPanel.SetActive(false);
        Destroy(listPanel);
        selectedRow = null;
        SetArtwork(characterArtwork, "Characters");
        var panel = SelectionPanel("Select a Character", characters.Length, 72, out var viewport, out var content);
        var session = admittedSession;
        bool CurrentRoster() => session != null && session == admittedSession && panel && listPanel == panel.gameObject;
        EnsurePreview(panel);
        if (characters.Length == 0)
            Stretch(Label("Empty list", viewport, "This account has no characters.", 17).rectTransform);
        for (int i = 0; i < characters.Length; i++)
        {
            var character = characters[i];
            var button = SelectionRow(content, character.Name, i, 72, out var row, out var background);
            Column(row, "Name and level", character.Name + "\nLevel " + character.Level, 0, .52f);
            Column(row, "Character details", character.Race + " " + character.Gender + "\n" + (Catalog?.Title(character.ClassId) ?? "Class " + character.ClassId), .52f, 1);
            if (preferredName == null ? i == 0 : string.Equals(character.Name, preferredName, StringComparison.OrdinalIgnoreCase))
            {
                HighlightCharacter(character, background);
                content.anchoredPosition = new Vector2(0, Mathf.Clamp(i * 72, 0, Mathf.Max(0, characters.Length * 72 - 226)));
            }
            button.onClick.AddListener(() =>
            {
                if (!CurrentRoster() || !CanChoose) return;
                HighlightCharacter(character, background);
                enterButton.interactable = true;
                selectionStatus.text = character.Name + "  ·  Level " + character.Level;
            });
        }
        createCharacterButton = ActionButton(panel, "Create Character", 1);
        Place((RectTransform)createCharacterButton.transform, -42, -209, 184, 52);
        createCharacterButton.onClick.AddListener(() => { if (CurrentRoster() && CanChoose && createCharacterButton.interactable && Catalog?.Choices.Count > 0) ShowCreation(); });
        enterButton = ActionButton(panel, "Select Character", 1);
        Place((RectTransform)enterButton.transform, 151, -209, 190, 52);
        enterButton.interactable = highlightedCharacter != null;
        enterButton.onClick.AddListener(() =>
        {
            if (!CurrentRoster() || highlightedCharacter == null || characterChoice == null || !characterChoice.TrySetResult((highlightedCharacter, null))) return;
            enterButton.interactable = false;
            createCharacterButton.interactable = false;
            selectionStatus.text = "Selecting " + highlightedCharacter.Name + "…";
        });
        var back = ActionButton(panel, "Back", -1);
        Place((RectTransform)back.transform, -193, -209, 108, 52);
        back.onClick.AddListener(() => { if (CurrentRoster()) CloseList(); });
        if (highlightedCharacter == null)
        {
            classPath.text = "";
            preview.Hide();
        }
    }

    private bool CanChoose => characterChoice != null && !characterChoice.Task.IsCompleted;

    private void ShowCreation()
    {
        string previous = highlightedCharacter?.Name;
        listPanel.SetActive(false);
        Destroy(listPanel);
        var panel = FramedPanel("Character creation", "Create a Character");
        listPanel = panel.gameObject;
        var session = admittedSession;
        bool CurrentForm() => session != null && session == admittedSession && panel && listPanel == panel.gameObject;
        creationForm = listPanel.AddComponent<CanvasGroup>();
        var choices = Catalog.Choices;
        var current = choices.First();

        Button[] Options(string title, float y)
        {
            var label = Label(title, panel, title, 20);
            label.color = Gold;
            label.alignment = TextAlignmentOptions.MidlineLeft;
            Place(label.rectTransform, -179, y, 106, 44);
            return new[] { ActionButton(panel, title, 0), ActionButton(panel, title, 0) };
        }
        var races = Options("Race", 104);
        var genders = Options("Gender", 51);
        var classes = Options("Class", -2);

        // Preserve two direct choices. Larger sets cycle in the same footprint.
        void Bind(Button[] buttons, float y, string[] labels, int selected, Action<int> choose)
        {
            bool cycle = labels.Length > 2;
            for (int i = 0; i < buttons.Length; ++i)
            {
                var button = buttons[i];
                button.onClick.RemoveAllListeners();
                button.gameObject.SetActive(i < labels.Length);
                if (i >= labels.Length) continue;
                Place((RectTransform)button.transform, cycle ? (i == 0 ? -97 : 84) : -41 + i * 180,
                    y, cycle ? (i == 0 ? 60 : 284) : 172, 44);
                var text = button.GetComponentInChildren<TMP_Text>();
                text.richText = false;
                text.enableAutoSizing = true;
                text.fontSizeMin = 12;
                text.fontSizeMax = 22;
                text.text = cycle ? (i == 0 ? "‹" : labels[selected] + "  ›") : labels[i];
                button.image.color = (cycle ? i == 1 : i == selected) ? new Color(.46f,.32f,.16f) : RowColor;
                int next = cycle ? (selected + (i == 0 ? -1 : 1) + labels.Length) % labels.Length : i;
                button.onClick.AddListener(() => { if (CurrentForm() && CanChoose) choose(next); });
            }
        }
        void UpdateOptions()
        {
            var byRace = choices.GroupBy(s => s.Race).ToArray();
            var byGender = choices.Where(s => s.Race == current.Race).GroupBy(s => s.Gender).ToArray();
            var starts = choices.Where(s => s.Race == current.Race && s.Gender == current.Gender).ToArray();
            Bind(races,104,byRace.Select(g=>g.First().RaceName).ToArray(),Array.FindIndex(byRace,g=>g.Key==current.Race),
                i => { if (current.Race != byRace[i].Key) current = byRace[i].OrderByDescending(s=>s.Gender==current.Gender).First(); UpdateOptions(); });
            Bind(genders,51,byGender.Select(g=>g.First().GenderName).ToArray(),Array.FindIndex(byGender,g=>g.Key==current.Gender),
                i => { current = byGender[i].OrderByDescending(s=>s.ClassId==current.ClassId).First(); UpdateOptions(); });
            Bind(classes,-2,starts.Select(s=>s.ClassName).ToArray(),Array.FindIndex(starts,s=>s.ClassId==current.ClassId),
                i => { current = starts[i]; UpdateOptions(); });
            preview.Show(current.RaceName,current.GenderName,current.ClassId,current.Key);
            classPath.text = Catalog.PathLabel(current.ClassId);
        }
        UpdateOptions();

        var caption = Label("Name label", panel, "Character name (3–32 letters)", 19);
        caption.color = Gold;
        caption.alignment = TextAlignmentOptions.MidlineLeft;
        Place(caption.rectTransform, 0, -51, 460, 30);
        var nameField = Instantiate(usernameInput, panel, false);
        nameField.name = "Character name";
        nameField.SetTextWithoutNotify("");
        nameField.characterLimit = 32;
        Place((RectTransform)nameField.transform, 0, -93, 460, 46);
        selectionStatus = Label("Creation status", panel, "", 19);
        Place(selectionStatus.rectTransform, 0, -151, 464, 54);
        ActionButton(panel, "Back", -153).onClick.AddListener(() =>
        {
            if (CurrentForm() && CanChoose) ShowCharacters(roster, previous);
        });
        ActionButton(panel, "Create", 85).onClick.AddListener(() =>
        {
            if (!CurrentForm() || !CanChoose) return;
            if (!CharacterDraft.ValidName(nameField.text))
            {
                selectionStatus.text = SecureCharacterClient.CreationFailure(1);
                nameField.ActivateInputField();
                return;
            }
            var draft = new CharacterDraft(current.Race, current.Gender, current.ClassId, nameField.text);
            if (!characterChoice.TrySetResult((null, draft))) return;
            creationForm.interactable = false;
            selectionStatus.text = "Creating " + draft.Name + ".";
        });
    }

    private void EnsurePreview(RectTransform panel)
    {
        if (preview != null) return;
        var area = Rect("Character preview", transform);
        area.SetSiblingIndex(panel.GetSiblingIndex());
        area.anchorMin = new Vector2(.39f, .09f);
        area.anchorMax = new Vector2(.97f, .94f);
        area.offsetMin = area.offsetMax = Vector2.zero;
        preview = area.gameObject.AddComponent<CharacterSelectionPreview>();
        var notice = Label("Preview status", area, "", 22);
        Stretch(notice.rectTransform);
        preview.Initialize(notice, previewModels);
        classPath = Label("Class path", area, "", 20);
        classPath.color = Gold;
        classPath.enableAutoSizing = true;
        classPath.fontSizeMin = 13;
        classPath.fontSizeMax = 20;
        classPath.overflowMode = TextOverflowModes.Ellipsis;
        var header = classPath.rectTransform;
        header.anchorMin = new Vector2(.04f, .9f);
        header.anchorMax = new Vector2(.96f, 1);
        header.offsetMin = header.offsetMax = Vector2.zero;
    }

    private static Color RowColor => new Color(.12f, .17f, .18f);

    private void HighlightCharacter(CharacterSummary character, Image background)
    {
        if (selectedRow != null) selectedRow.color = RowColor;
        selectedRow = background;
        background.color = new Color(.43f, .33f, .16f);
        highlightedCharacter = character;
        classPath.text = Catalog?.PathLabel(character.ClassId) ?? "";
        preview.Show(character.Race, character.Gender, character.ClassId, Catalog?.Body(character.Race, character.Gender));
    }

    private void Column(RectTransform row, string title, string value, float left, float right)
    {
        var label = Label(title, row, value, 19);
        if (left == 0) label.alignment = TextAlignmentOptions.MidlineLeft;
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        var rect = label.rectTransform;
        rect.anchorMin = new Vector2(left, 0);
        rect.anchorMax = new Vector2(right, 1);
        rect.offsetMin = new Vector2(12, 0);
        rect.offsetMax = new Vector2(-4, 0);
    }

    private void CloseList()
    {
        if (preview != null)
        {
            preview.gameObject.SetActive(false);
            Destroy(preview.gameObject);
            preview = null;
        }
        CancelConnections();
        if (listPanel != null) Destroy(listPanel);
        selectedWorld = null;
        listPanel = null;
        SelectedWorldId = null;
        selectedRow = null;
        feedback.text = "";
        SetArtwork(loginArtwork, "Login");
        SetFormVisible(true);
    }

    private void SetFormVisible(bool visible)
    {
        form.gameObject.SetActive(visible);
    }

    private TMP_Text Label(string name, Transform parent, string value, int size)
    {
        var label = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = usernameInput.textComponent.font;
        label.fontSize = size;
        label.color = Ivory;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.richText = false;
        label.text = value;
        return label;
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static void Place(RectTransform rect, float x, float y, float width, float height)
    {
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, height);
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private void CancelConnections()
    {
        var attempt = pending;
        pending = null;
        var game = admittedSession;
        admittedSession = null;
        enterRequested?.TrySetCanceled();
        enterRequested = null;
        characterChoice?.TrySetCanceled();
        characterChoice = null;
        highlightedCharacter = null;
        roster = null;
        metadata = null;
        creationForm = null;
        attempt?.Cancel();
        loginSession?.Dispose();
        loginSession = null;
        game?.Dispose();
    }

    private void OnDisable()
    {
        if (listPanel != null) CloseList();
        else CancelConnections();
        loginButton.interactable = true;
        feedback.text = "";
    }
    public void OnLoginSuccessful() => gameObject.SetActive(false);
}
