using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class NpcHtmlWindow : MonoBehaviour
{
    static NpcHtmlWindow _instance;
    public static bool DiagnosticsEnabled = false; // Enable temporarily when tracing an interaction.
    public static void Trace(string message) { if (DiagnosticsEnabled) Debug.Log("[NPC dialogue] " + message); }
    public static NpcHtmlWindow Instance
    {
        get
        {
            if (!_instance) _instance = FindAnyObjectByType<NpcHtmlWindow>(FindObjectsInactive.Include);
            if (_instance) _instance.Initialize();
            return _instance;
        }
    }
    bool _initialized;
    bool Initialize()
    {
        if (_initialized) return true;
        if (!_contentText || !_buttonContainer || !_buttonTemplate)
        {
            Debug.LogError("[NPC dialogue] Missing required body, action container or button template in scene " + gameObject.scene.name, this);
            return false;
        }
        if (!_buttonTemplate.GetComponentInChildren<TextMeshProUGUI>(true))
        {
            Debug.LogError("[NPC dialogue] Action template has no TMP label.", this);
            return false;
        }
        _initialized = true;
        _buttonTemplate.gameObject.SetActive(false);
        if (_close) _close.onClick.AddListener(Hide);
        Trace("Initialized scene=" + gameObject.scene.name + " layout=" + (_close ? "extended" : "legacy"));
        return true;
    }
    void Status(string message) { if (_status) _status.text = message; else if (message.Length > 0) Debug.LogWarning("[NPC dialogue] " + message); }
    [SerializeField] private TextMeshProUGUI _contentText;
    [SerializeField] private Transform _buttonContainer;
    [SerializeField] private Button _buttonTemplate;
    [SerializeField] private TextMeshProUGUI _heading, _title, _status;
    [SerializeField] private ScrollRect _scroll;
    [SerializeField] private Button _close;
    [SerializeField] private bool _responsiveLayout;
    readonly List<Button> _buttons = new List<Button>();
    int _npcObjectId, _npcTemplateId;
    string _requestId = "", _token = "";
    Npc _npc;
    float _sentAt;
    bool _waiting;
    HashSet<string> _allowed;
    string _body;
    readonly List<NpcDialogueMarkup.Option> _navigation=new();
    List<TrainingSession.Offer> _offers;
    TrainingSession _training;
    long _balance;
    int _pageIndex;
    bool _consumed;
    string _confirmation;
    const int PageSize=5;
    public int NpcObjectId => _npcObjectId;
    public int NpcTemplateId => _npcTemplateId;

    void Awake()
    {
        _instance = this;
        // Lazy initialization also supports a scene with an initially inactive window.
        // Do not hide on its first activation if Begin already initialized a conversation.
        bool firstInitialization = !_initialized;
        Initialize();
        if (firstInitialization) gameObject.SetActive(false);
    }
    public string Begin(int id)
    {
        if (!Initialize()) return null;
        Hide();
        _npcObjectId = id;
        _requestId = Guid.NewGuid().ToString("N");
        Trace("Begin npc=" + id);
        return _requestId;
    }
    public void Receive(string[] p, string html)
    {
        if (!Initialize()) return;
        if (p.Length != 9 || p[4] != _requestId || p[0] != _npcObjectId.ToString()) { Trace("Ignored stale/mismatched response"); return; }
        if (p[8] != "page" && p[3] != _token) return;
        if (p[8] == "close")
        {
            WarehouseWindow.CancelOpening(_npcObjectId, serverClosed: true);
            Hide();
            return;
        }
        if (p[8] == "guild")
        {
            int npcId = _npcObjectId;
            Hide();
            GuildCreateWindow.Instance?.Show(npcId);
            return;
        }
        if (p[8] == "error")
        {
            WarehouseWindow.CancelOpening(_npcObjectId);
            Status(html);
            _waiting = false;
            return;
        }
        _token = p[3];
        _npcTemplateId = int.Parse(p[1]);
        _npc = FindObjectsByType<Npc>().FirstOrDefault(n => n.ObjectId == _npcObjectId);
        if (!ValidNpc()) { Trace("Response rejected: NPC missing or outside interaction range"); Hide(); return; }
        if (_heading) _heading.text = Decode(p[5]);
        if (_title) _title.text = Decode(p[6]);
        Status("");
        _waiting = false;
        ClearButtons();
        if (_responsiveLayout)
        {
            var panel = (RectTransform)transform;
            var parent = transform.parent as RectTransform;
            panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, parent ? Mathf.Min(520, parent.rect.width - 32) : 520);
        }
        _allowed = new HashSet<string>(Decode(p[7]).Split('\n'));
        _body = NpcDialogueMarkup.Text(html);
        _offers=null;
        _training=TrainingSession.Current;
        _consumed=false;
        _confirmation=null;
        _pageIndex=0;
        _navigation.Clear();
        var options = NpcDialogueMarkup.Buttons(html);
        // Older scenes have no permanent close button. Reuse their styled action template.
        if (!_close && !options.Any(o => o.Action == "close" || o.Action == "close 0"))
        { options.Add(new NpcDialogueMarkup.Option { Label = "Close", Action = "close" }); _allowed.Add("close"); }
        _navigation.AddRange(options);
        Render();
    }

    void AddButton(string text,bool enabled,Action click,int skillId=0)
    {
        var button = Instantiate(_buttonTemplate, _buttonContainer);
        button.gameObject.SetActive(true);
        button.onClick.RemoveAllListeners();
        var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        label.richText=false;
        label.text=text;
        if(skillId>0)
        {
            var skill=SkillDatabase.Current.DisplaySkill(skillId);
            label.margin=new Vector4(42,0,4,0);
            var icon=new GameObject("Skill",typeof(RectTransform),typeof(UnityEngine.UI.Image)).GetComponent<UnityEngine.UI.Image>();
            icon.transform.SetParent(button.transform,false);
            icon.raycastTarget=false;
            icon.sprite=skill.Icon;
            icon.preserveAspect=true;
            icon.rectTransform.anchorMin=icon.rectTransform.anchorMax=new Vector2(0,.5f);
            icon.rectTransform.anchoredPosition=new Vector2(22,0);
            icon.rectTransform.sizeDelta=new Vector2(32,32);
            button.gameObject.AddComponent<TrainingHover>().Skill=skill;
        }
        button.interactable=enabled;
        var layout=button.GetComponent<LayoutElement>();
        if (layout) layout.preferredHeight=Mathf.Max(48,
            label.GetPreferredValues(text,_responsiveLayout ? Mathf.Max(120,((RectTransform)transform).rect.width-84):390,0).y+20);
        button.onClick.AddListener(()=>click());
        _buttons.Add(button);
    }

    internal void TrainingOptions(TrainingSession session,int npc,string token,long balance,List<TrainingSession.Offer> offers)
    {
        if(session!=_training || npc!=_npcObjectId || token!=_token || _waiting || _consumed || !ValidNpc()) return;
        _offers=offers;
        _balance=balance;
        _pageIndex=0;
        _confirmation=null;
        Render();
    }

    internal void UpdateTrainingBalance(long balance)
    {
        if(_offers==null || _consumed || !isActiveAndEnabled) return;
        _balance=balance;
        _contentText.text=Body();
    }

    internal void TrainingResult(int npc,string token,string message)
    {
        if(npc!=_npcObjectId || token!=_token) return;
        _waiting=false;
        _consumed=true;
        _contentText.richText=false;
        _contentText.text=message;
        Status("Speak to the trainer again to refresh.");
        ClearButtons();
        AddButton("Close",true,Hide);
        Layout();
    }

    string Body() => _offers==null ? _body :
        _body+"\n\n<b>Training</b>    SP "+(PlayerProgressUI.Instance && PlayerProgressUI.Instance.PointsDisabled?"Disabled":_balance.ToString())+
        (_offers.Count==0?"\nNo available training.":"\nEligibility is shown at page opening.");

    void Render()
    {
        ClearButtons();
        _confirmation=null;
        _contentText.richText=true;
        _contentText.text=Body();
        string token=_token;
        foreach(var option in _navigation)
        {
            bool learn=option.Action.StartsWith("learnskill ",StringComparison.Ordinal);
            if(learn && _training!=null) continue;
            bool issued=_allowed.Contains(option.Action);
            AddButton(option.Label+(issued?"":" (unavailable)"),issued,()=>{
                if(learn) Confirm(option.Action,token,option.Label,null);
                else Click(option.Action,token);
            });
        }
        if(_offers!=null)
        {
            if(_pageIndex>0) AddButton("Previous skills",true,()=>{_pageIndex--;Render();});
            foreach(var o in _offers.Skip(_pageIndex*PageSize).Take(PageSize))
            {
                bool issued=_allowed.Contains(o.Action);
                string label=SkillPresentation.OfferText(o);
                if(o.Reason=="ready" && !issued) label+="\nNot issued on this page";
                AddButton(label,issued && o.Reason=="ready",()=>Confirm(o.Action,token,label,o),o.Id);
            }
            if((_pageIndex+1)*PageSize<_offers.Count) AddButton("More skills",true,()=>{_pageIndex++;Render();});
        }
        Layout();
    }

    void Confirm(string action,string token,string label,TrainingSession.Offer offer)
    {
        if(_waiting || _consumed || token!=_token || !_allowed.Contains(action) || !ValidNpc()) return;
        if(_training!=TrainingSession.Current || _training!=null &&
            (offer==null || offer.Reason!="ready" || !_offers.Contains(offer) || _training.Pending)) return;
        _confirmation=action;
        ClearButtons();
        AddButton("Confirm "+(offer?.Current>0?"upgrade":"learning")+"\n"+label,true,()=>{
            if(_confirmation!=action || token!=_token || _waiting || _consumed || !ValidNpc() ||
                !GameServerConnection.Instance || !GameServerConnection.Instance.IsConnected ||
                _training!=TrainingSession.Current || !_allowed.Contains(action)) return;
            if(_training!=null && !_training.Begin(_npcObjectId,token,offer)) return;
            _confirmation=null;
            _consumed=true;
            Click(action,token);
        });
        AddButton("Cancel",true,()=>{if(token==_token && !_consumed) Render();});
        Layout();
    }

    void Layout()
    {
        gameObject.SetActive(true);
        transform.SetAsLastSibling();
        Canvas.ForceUpdateCanvases();
        if (_scroll && _scroll.content)
        {
            LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            if (_responsiveLayout)
            {
                var panel = (RectTransform)transform;
                var parent = transform.parent as RectTransform;
                float maxHeight = parent ? Mathf.Min(620, parent.rect.height - 32) : 620;
                float height = Mathf.Clamp(LayoutUtility.GetPreferredHeight(_scroll.content) + 146, Mathf.Min(260, maxHeight), maxHeight);
                panel.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
                Canvas.ForceUpdateCanvases();
                LayoutRebuilder.ForceRebuildLayoutImmediate(_scroll.content);
            }
            _scroll.verticalNormalizedPosition = 1;
        }
        Trace("Opened npc=" + _npcObjectId + " template=" + _npcTemplateId + " buttons=" + _buttons.Count);
    }
    static string Decode(string value) => System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(value));
    void Click(string action, string token)
    {
        if (_waiting || token != _token || !ValidNpc() || !_allowed.Contains(action)) return;
        if (action == "close" || action == "close 0") { Hide(); return; }
        if ((action == "warehouse 1" || action == "warehouse 2") &&
            !WarehouseWindow.Begin(_npcObjectId, action == "warehouse 1" ? WarehouseSession.Deposit : WarehouseSession.Withdraw))
        {
            Status("Warehouse unavailable or a transfer is still pending.");
            return;
        }
        _waiting = true;
        _sentAt = Time.unscaledTime;
        Status("Waiting for the server…");
        Trace("Action npc=" + _npcObjectId + " action=" + action);
        foreach (var button in _buttons) button.interactable = false;
        GameServerConnection.Instance?.SendNpcDialogueAction(_npcObjectId, token, action);
    }
    bool ValidNpc() => _npc && LocalPlayer.Instance &&
        Vector3.SqrMagnitude(LocalPlayer.Instance.Position - _npc.transform.position) <= 9.25f;
    void Update()
    {
        if (!ValidNpc() || !GameServerConnection.Instance || !GameServerConnection.Instance.IsConnected) { Hide(); return; }
        if (_waiting && Time.unscaledTime - _sentAt > 10f)
        {
            _waiting = false;
            Status("No response. Close this window and speak to the NPC again.");
        }
    }
    internal void InvalidateTrainer()
    {
        if(_offers!=null || _allowed?.Any(x=>x.StartsWith("learnskill ",StringComparison.Ordinal))==true)Hide();
    }
    public void Hide()
    {
        WarehouseWindow.CancelOpening(_npcObjectId);
        if (_token.Length > 0) GameServerConnection.Instance?.SendNpcDialogueAction(_npcObjectId, _token, "close");
        _token = _requestId = "";
        _offers=null;
        _training=null;
        _confirmation=null;
        _allowed=null;
        _navigation.Clear();
        _npcObjectId = _npcTemplateId = 0;
        _npc = null;
        _waiting = false;
        ClearButtons();
        gameObject.SetActive(false);
    }
    void ClearButtons()
    {
        foreach (var button in _buttons)
        {
            if (!button) continue;
            button.onClick.RemoveAllListeners();
            button.gameObject.SetActive(false);
            Destroy(button.gameObject);
        }
        _buttons.Clear();
    }
    void OnDestroy() { if (_instance == this) _instance = null; }
    void OnDisable() { if (_token.Length > 0) Hide(); }
}

internal sealed class TrainingHover : MonoBehaviour, UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
{
    internal SkillClientData Skill;
    public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e)=>ItemTooltipUI.Instance?.ShowSkill(Skill,(RectTransform)transform);
    public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e)=>ItemTooltipUI.Instance?.HideFrom((RectTransform)transform);
    void OnDisable()=>OnPointerExit(null);
}
