using System;
using System.IO;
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
    public bool UseLegacyGameServerLogin => useLegacyGameServerLogin;

    private Button loginButton;
    private TMP_Text feedback;
    private CancellationTokenSource pending;
    private GameObject listPanel;
    private Image selectedRow;
    private LoginWorld selectedWorld;
    private Button enterButton;
    private TMP_Text selectionStatus;
    private SecureTlsConnection loginSession;
    private SecureTlsConnection admittedSession;
    private TaskCompletionSource<CharacterSummary> characterChoice;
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
        feedback = Label("Login status", transform, disconnectMessage ?? "", 14);
        disconnectMessage = null;
        Place(feedback.rectTransform, 0, -103, 390, 32);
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
        var panel = SelectionPanel("Select a server", worlds.Length, 36, out var viewport, out var content);
        if (worlds.Length == 0)
            Stretch(Label("Empty list", viewport, "No servers available.", 17).rectTransform);
        for (int i = 0; i < worlds.Length; i++)
        {
            var world = worlds[i];
            var button = SelectionRow(content, "Server " + world.Id, i, 36, out var row, out var background);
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
        enterButton = ActionButton(panel, "Enter Server", 82);
        enterButton.interactable = false;
        enterButton.onClick.AddListener(EnterServer);
        ActionButton(panel, "Back", -82).onClick.AddListener(CloseList);
    }

    private RectTransform SelectionPanel(string title, int count, int rowHeight,
        out RectTransform viewport, out RectTransform content)
    {
        var panel = Rect(title, transform);
        Stretch(panel);
        listPanel = panel.gameObject;
        panel.gameObject.AddComponent<Image>().color = new Color(.09f, .10f, .13f);
        Place(Label("Heading", panel, title, 22).rectTransform, 0, 99, 380, 38);

        viewport = Rect("List", panel);
        Place(viewport, 0, 19, 380, 112);
        viewport.gameObject.AddComponent<Image>().color = new Color(.13f, .15f, .18f);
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
        selectionStatus = Label("Selection status", panel, "", 15);
        Place(selectionStatus.rectTransform, 0, -60, 380, 42);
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
        Place(rect, x, -99, 150, 32);
        var image = rect.gameObject.AddComponent<Image>();
        image.color = RowColor;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        Stretch(Label("Caption", rect, caption, 17).rectTransform);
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
            var characters = await SecureCharacterClient.ListAsync(session.Stream, deadline.Token);
            if (admittedSession != session) return;
            deadline.CancelAfter(Timeout.Infinite);
            ShowCharacters(characters);
            while (admittedSession == session)
            {
                var choice = new TaskCompletionSource<CharacterSummary>(TaskCreationOptions.RunContinuationsAsynchronously);
                characterChoice = choice;
                // Keep exactly one read pending while the player chooses. EOF also wakes an idle list.
                var reply = SecureCharacterClient.ReadChoiceAsync(session.Stream, deadline.Token);
                try
                {
                    await Task.WhenAny(choice.Task, reply);
                    if (admittedSession != session) return;
                    if (reply.IsCompleted)
                    {
                        await reply;
                        throw new InvalidDataException("Unexpected character selection response.");
                    }
                    var character = await choice.Task;
                    characterChoice = null;
                    deadline.CancelAfter(TimeSpan.FromSeconds(20));
                    await SecureCharacterClient.SendChoiceAsync(session.Stream, character.Id, deadline.Token);
                    bool accepted = await reply;
                    if (admittedSession != session) return;
                    deadline.CancelAfter(Timeout.Infinite);
                    if (accepted)
                    {
                        await OfferWorldEntry(session, character, deadline);
                        return;
                    }
                    selectionStatus.text = "GameServer declined this character. Choose again.";
                    enterButton.interactable = true;
                }
                finally
                {
                    // A canceled choice or failed write must also finish its outstanding read.
                    if (!reply.IsCompleted) session.Dispose();
                    try { await reply; } catch { /* The enclosing operation reports the failure. */ }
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
            CloseList();
            feedback.text = message;
        }
    }

    private async Task OfferWorldEntry(SecureTlsConnection session, CharacterSummary character, CancellationTokenSource deadline)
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
            if (!request.TrySetResult(true)) return;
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
            var initial = await channel.EnterAsync(first, deadline.Token);
            if (admittedSession != session) return;
            deadline.CancelAfter(Timeout.Infinite);
            deadline.Token.ThrowIfCancellationRequested();
            gameplay.InstallSecure(channel, initial, character.Name);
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

    private void ShowCharacters(CharacterSummary[] characters)
    {
        listPanel.SetActive(false);
        Destroy(listPanel);
        selectedRow = null;
        var panel = SelectionPanel("Select a character", characters.Length, 52, out var viewport, out var content);
        if (characters.Length == 0)
            Stretch(Label("Empty list", viewport, "This account has no characters.", 17).rectTransform);
        for (int i = 0; i < characters.Length; i++)
        {
            var character = characters[i];
            var button = SelectionRow(content, character.Name, i, 52, out var row, out var background);
            Column(row, "Name and level", character.Name + "\nLevel " + character.Level, 0, .52f);
            Column(row, "Character details", character.Race + " " + character.Gender + "\nClass " + character.ClassId, .52f, 1);
            button.onClick.AddListener(() =>
            {
                if (characterChoice == null || characterChoice.Task.IsCompleted) return;
                if (selectedRow != null) selectedRow.color = RowColor;
                selectedRow = background;
                background.color = new Color(.43f, .33f, .16f);
                highlightedCharacter = character;
                enterButton.interactable = true;
                selectionStatus.text = character.Name + " (ID " + character.Id + ")";
            });
        }
        enterButton = ActionButton(panel, "Select Character", 82);
        enterButton.interactable = false;
        enterButton.onClick.AddListener(() =>
        {
            if (highlightedCharacter == null || characterChoice == null || !characterChoice.TrySetResult(highlightedCharacter)) return;
            enterButton.interactable = false;
            selectionStatus.text = "Selecting " + highlightedCharacter.Name + "…";
        });
        ActionButton(panel, "Back", -82).onClick.AddListener(CloseList);
    }

    private static Color RowColor => new Color(.22f, .25f, .30f);

    private void Column(RectTransform row, string title, string value, float left, float right)
    {
        var label = Label(title, row, value, 16);
        label.overflowMode = TextOverflowModes.Ellipsis;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        var rect = label.rectTransform;
        rect.anchorMin = new Vector2(left, 0);
        rect.anchorMax = new Vector2(right, 1);
        rect.offsetMin = new Vector2(4, 0);
        rect.offsetMax = new Vector2(-4, 0);
    }

    private void CloseList()
    {
        CancelConnections();
        if (listPanel != null) Destroy(listPanel);
        selectedWorld = null;
        listPanel = null;
        SelectedWorldId = null;
        selectedRow = null;
        feedback.text = "";
        SetFormVisible(true);
    }

    private void SetFormVisible(bool visible)
    {
        usernameInput.gameObject.SetActive(visible);
        passwordInput.gameObject.SetActive(visible);
        loginButton.gameObject.SetActive(visible);
        feedback.gameObject.SetActive(visible);
    }

    private TMP_Text Label(string name, Transform parent, string value, int size)
    {
        var label = Rect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        label.font = usernameInput.textComponent.font;
        label.fontSize = size;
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
