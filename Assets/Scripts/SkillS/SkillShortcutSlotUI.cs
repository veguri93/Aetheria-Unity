using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class SkillShortcutSlotUI :
    MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler,
    IPointerClickHandler,
    IDropHandler,
    IBeginDragHandler,
    IDragHandler,
    IEndDragHandler,
    IShortcutDragSource
{
    [SerializeField]
    private Image icon;

    [SerializeField]
    private Image cooldownOverlay;

    [SerializeField]
    private TMP_Text keyText;
    [SerializeField]
    private Outline toggleActiveOutline;
    private int slotNumber;
    private PotionSlotFeedback potionFeedback;

    private ShortcutType shortcutType =
        ShortcutType.None;

    private int referenceId;

    private PlayerInteraction playerInteraction;
    private Canvas rootCanvas;

    private GameObject dragIconObject;

    private bool dragDropHandled;
    private bool unavailable;
    private long dragRevision;

    public int SlotNumber =>
        slotNumber;

    public ShortcutType ShortcutType =>
        shortcutType;

    public int ReferenceId =>
        referenceId;

    public bool HasShortcut =>
        shortcutType != ShortcutType.None &&
        referenceId > 0;

    public int SkillId =>
        shortcutType == ShortcutType.Skill
            ? referenceId
            : 0;

    public int ShortcutReferenceId =>
        referenceId;

    public Sprite ShortcutIcon =>
        icon != null
            ? icon.sprite
            : null;

    private void OnEnable()
    {
        ClientInventory.Changed+=RefreshItemPolicy;
        RefreshItemPolicy();
    }
    bool hovering;
    public void OnPointerEnter(PointerEventData e) { hovering=true; RefreshHover(); }
    public void OnPointerExit(PointerEventData e)
    {
        hovering=false;
        ItemTooltipUI.Instance?.HideFrom((RectTransform)transform);
    }
    void RefreshHover()
    {
        if(hovering && shortcutType==ShortcutType.Skill && referenceId>0)
            ItemTooltipUI.Instance?.ShowSkill(SkillDatabase.Current.DisplaySkill(referenceId),(RectTransform)transform);
    }
    private void OnDisable()
    {
        ClientInventory.Changed-=RefreshItemPolicy;
        OnPointerExit(null);
    }
    private void RefreshItemPolicy()
    {
        if(shortcutType!=ShortcutType.Item)return;
        unavailable=!ItemPolicy.Actionable(referenceId);
        if(icon)icon.color=unavailable?new Color(.42f,.42f,.42f,.72f):Color.white;
        if(keyText)keyText.text=(slotNumber<=12?$"F{slotNumber}":"")+(unavailable?" OFF":"");
    }

    private void Awake()
    {
        playerInteraction =
            FindAnyObjectByType<PlayerInteraction>();

        rootCanvas =
            GetComponentInParent<Canvas>();

        if (cooldownOverlay != null)
        {
            cooldownOverlay.type =
                Image.Type.Filled;

            cooldownOverlay.fillMethod =
                Image.FillMethod.Radial360;

            cooldownOverlay.fillOrigin =
                (int)Image.Origin360.Top;

            cooldownOverlay.fillClockwise =
                true;

            cooldownOverlay.fillAmount =
                0f;

            cooldownOverlay.raycastTarget =
                false;

            cooldownOverlay.gameObject.SetActive(
                false);

        }
        if (toggleActiveOutline != null)
        {
            toggleActiveOutline.enabled =
                false;
        }
    }

    private void Update()
    {
        UpdateCooldownVisual();
        UpdateToggleVisual();
    }

    private void UpdateCooldownVisual()
    {
        if (cooldownOverlay == null)
            return;

        if (shortcutType != ShortcutType.Skill ||
            referenceId <= 0)
        {
            cooldownOverlay.fillAmount =
                0f;

            cooldownOverlay.gameObject.SetActive(
                false);

            return;
        }

        float remaining =
            SkillReuseTracker
                .GetNormalizedRemaining(
                    referenceId);

        if (remaining <= 0f)
        {
            cooldownOverlay.fillAmount =
                0f;

            cooldownOverlay.gameObject.SetActive(
                false);

            return;
        }

        cooldownOverlay.gameObject.SetActive(
            true);

        cooldownOverlay.fillAmount =
            remaining;
    }

    public void Initialize(
        int number)
    {
        slotNumber =
            number;

        if (keyText != null)
        {
            keyText.text =
                number <= 12 ? $"F{number}" : "";
        }

        ShortcutSlotFeedback.Apply(this, icon, cooldownOverlay, keyText);
        ClearShortcut();
    }
    private void UpdateToggleVisual()
    {
        if (toggleActiveOutline == null)
            return;

        bool active =
            shortcutType == ShortcutType.Skill &&
            referenceId > 0 &&
            SkillToggleTracker.IsActive(
                referenceId);

        toggleActiveOutline.enabled =
            active;
    }
    public void SetSkill(
        SkillClientData skill)
    {
        SetShortcut(
            ShortcutType.Skill,
            skill.SkillId,
            skill.Icon);
    }

    public void SetItem(
        int itemId,
        Sprite itemSprite)
    {
        SetShortcut(
            ShortcutType.Item,
            itemId,
            itemSprite);
    }

    public void SetShortcut(
        ShortcutType type,
        int id,
        Sprite sprite)
    {
        if (type == ShortcutType.None ||
            id <= 0)
        {
            ClearShortcut();
            return;
        }

        shortcutType =
            type;

        referenceId =
            id;
        RefreshHover();
        WarehouseItemHover.Attach(gameObject,type==ShortcutType.Item ? id : 0);

        unavailable = type==ShortcutType.Item && !ItemPolicy.Actionable(id) || type==ShortcutType.Skill && TrainingSession.Current is TrainingSession session &&
            !session.Allows(slotNumber,id);
        if(icon) icon.color=unavailable ? new Color(.42f,.42f,.42f,.72f) : Color.white;
        if(keyText) keyText.text=(slotNumber<=12 ? $"F{slotNumber}" : "")+(unavailable ? " OFF" : "");

        SetIcon(
            sprite);

        if (type == ShortcutType.Item && icon && PotionSlotFeedback.IsPotion(id))
        {
            if (!potionFeedback) potionFeedback = icon.gameObject.AddComponent<PotionSlotFeedback>();
            potionFeedback.Bind(id, true);
        }
        else if (potionFeedback) potionFeedback.enabled = false;

        if (cooldownOverlay != null)
        {
            if (type == ShortcutType.Skill)
            {
                cooldownOverlay.sprite =
                    sprite;

                cooldownOverlay.preserveAspect =
                    true;
            }
            else
            {
                cooldownOverlay.sprite =
                    null;

                cooldownOverlay.fillAmount =
                    0f;

                cooldownOverlay.gameObject.SetActive(
                    false);
            }
        }
    }

    public void ClearShortcut()
    {
        ItemTooltipUI.Instance?.HideFrom((RectTransform)transform);
        WarehouseItemHover.Attach(gameObject,0);
        unavailable=false;
        if(keyText) keyText.text=slotNumber<=12 ? $"F{slotNumber}" : "";
        if (potionFeedback) potionFeedback.enabled = false;
        shortcutType =
            ShortcutType.None;

        referenceId =
            0;

        if (icon != null)
        {
            icon.sprite =
                null;

            icon.gameObject.SetActive(
                false);
        }

        if (cooldownOverlay != null)
        {
            cooldownOverlay.sprite =
                null;

            cooldownOverlay.fillAmount =
                0f;

            cooldownOverlay.gameObject.SetActive(
                false);
        }
        if (toggleActiveOutline != null)
        {
            toggleActiveOutline.enabled =
                false;
        }
    }

    public void OnDrop(
        PointerEventData eventData)
    {
        if (eventData.pointerDrag == null)
            return;

        IShortcutDragSource dragSource =
            FindShortcutDragSource(
                eventData.pointerDrag);

        if (dragSource == null)
            return;

        (dragSource as InventorySlotUI)?.MarkDropHandled();

        if (dragSource.ShortcutReferenceId <= 0 || dragSource.ShortcutType==ShortcutType.Item && !ItemPolicy.Actionable(dragSource.ShortcutReferenceId))
            return;

        if (dragSource is SkillShortcutSlotUI sourceSlot)
        {
            if(sourceSlot.unavailable || sourceSlot.dragRevision!=(TrainingSession.Current?.Revision??0) || unavailable)
            {
                sourceSlot.dragDropHandled=true;
                return;
            }
            HandleShortcutSlotDrop(
                sourceSlot);

            return;
        }

        SetShortcut(
            dragSource.ShortcutType,
            dragSource.ShortcutReferenceId,
            dragSource.ShortcutIcon);

        SaveShortcutState();
    }

    private void HandleShortcutSlotDrop(
        SkillShortcutSlotUI sourceSlot)
    {
        if (sourceSlot == this)
        {
            sourceSlot.dragDropHandled =
                true;

            return;
        }

        ShortcutType oldType =
            shortcutType;

        int oldReferenceId =
            referenceId;

        Sprite oldIcon =
            ShortcutIcon;

        ShortcutType sourceType =
            sourceSlot.ShortcutType;

        int sourceReferenceId =
            sourceSlot.ReferenceId;

        Sprite sourceIcon =
            sourceSlot.ShortcutIcon;

        SetShortcut(
            sourceType,
            sourceReferenceId,
            sourceIcon);

        if (oldType == ShortcutType.None ||
            oldReferenceId <= 0)
        {
            sourceSlot.ClearShortcut();
        }
        else
        {
            sourceSlot.SetShortcut(
                oldType,
                oldReferenceId,
                oldIcon);
        }

        sourceSlot.dragDropHandled =
            true;

        SaveShortcutState();
        sourceSlot.SaveShortcutState();
    }

    public void OnPointerClick(
        PointerEventData eventData)
    {
        if (eventData.dragging || dragIconObject != null) return;
        if (eventData.button !=
            PointerEventData.InputButton.Left)
        {
            return;
        }

        if (!HasShortcut)
            return;

        if (playerInteraction == null)
        {
            playerInteraction =
                FindAnyObjectByType<PlayerInteraction>();
        }

        playerInteraction?.ActivateShortcut(
            slotNumber);
    }

    public void OnBeginDrag(
        PointerEventData eventData)
    {
        if (!HasShortcut || unavailable)
            return;
        dragRevision=TrainingSession.Current?.Revision??0;

        if (rootCanvas == null)
            return;

        dragDropHandled =
            false;

        dragIconObject =
            new GameObject(
                "ShortcutDragIcon",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image));

        dragIconObject.transform.SetParent(
            rootCanvas.transform,
            false);

        dragIconObject.transform.SetAsLastSibling();

        Image dragImage =
            dragIconObject.GetComponent<Image>();

        dragImage.sprite =
            ShortcutIcon;

        dragImage.preserveAspect =
            true;

        dragImage.raycastTarget =
            false;

        RectTransform dragRect =
            dragIconObject.GetComponent<RectTransform>();

        dragRect.sizeDelta =
            new Vector2(
                32f,
                32f);

        dragRect.position =
            eventData.position;
    }

    public void OnDrag(
        PointerEventData eventData)
    {
        if (dragIconObject == null)
            return;

        dragIconObject.transform.position =
            eventData.position;
    }

    public void OnEndDrag(
        PointerEventData eventData)
    {
        if(!dragIconObject) return;
        if (dragIconObject != null)
        {
            Destroy(
                dragIconObject);

            dragIconObject =
                null;
        }

        if (!HasShortcut)
            return;

        if (dragDropHandled || unavailable || dragRevision!=(TrainingSession.Current?.Revision??0))
            return;

        ClearShortcut();

        SaveShortcutState();
    }

    private void SaveShortcutState()
    {
        GameServerConnection.Instance?
            .SendShortcutUpdateRequest(
                0,
                slotNumber,
                shortcutType,
                referenceId);
    }

    private static IShortcutDragSource FindShortcutDragSource(
        GameObject sourceObject)
    {
        MonoBehaviour[] behaviours =
            sourceObject.GetComponents<MonoBehaviour>();

        foreach (MonoBehaviour behaviour in behaviours)
        {
            if (behaviour is IShortcutDragSource dragSource)
                return dragSource;
        }

        return null;
    }

    private void SetIcon(
        Sprite sprite)
    {
        if (icon == null)
            return;

        RegistryDisplay.Bind(icon, sprite, shortcutType == ShortcutType.Skill ? 0 : referenceId, "I");

        icon.gameObject.SetActive(
            sprite != null);
    }
}
