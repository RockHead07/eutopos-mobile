using System;
using Eutopos.Core.Capture;
using LitMotion;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Eutopos.Capture
{
    public sealed class CaptureUi
    {
        // Eutopos Dark Palette + Lightweight iOS Glassmorphism Tokens
        static readonly Color Backdrop = new Color32(32, 34, 37, 255);          // #202225
        static readonly Color Panel = new Color32(41, 43, 47, 255);             // #292B2F
        static readonly Color SurfaceNeutral = new Color32(47, 49, 54, 255);    // #2F3136
        static readonly Color BorderLine = new Color32(64, 68, 75, 255);        // #40444B
        static readonly Color Accent = new Color32(130, 171, 142, 255);         // #82AB8E
        static readonly Color AccentBright = new Color32(136, 216, 158, 255);   // #88D89E
        static readonly Color AccentGlass = new Color32(146, 214, 166, 232);    // frosted sage-mint active pill
        static readonly Color OnAccent = new Color32(18, 24, 20, 255);          // #121814
        static readonly Color Ink = new Color32(240, 245, 241, 255);            // #F0F5F1
        static readonly Color Muted = new Color32(159, 179, 164, 255);          // #9FB3A4
        static readonly Color InkSecondary = new Color32(238, 243, 239, 188);
        static readonly Color StatusOk = new Color32(136, 216, 158, 255);       // #88D89E
        static readonly Color StatusWarn = new Color32(233, 185, 88, 255);      // #E9B958
        static readonly Color StatusBad = new Color32(242, 139, 118, 255);      // #F28B76

        // iPhone-inspired translucent dark frost surfaces + luminous directional specular rim
        static readonly Color GlassSurface = new Color32(28, 31, 35, 166);      // smoky iOS dark glass (~65%)
        static readonly Color GlassElevated = new Color32(28, 31, 35, 208);     // banners / toast (~82%)
        static readonly Color GlassModal = new Color32(34, 37, 42, 234);        // modal card (~92%)
        static readonly Color GlassRim = new Color32(255, 255, 255, 118);       // directional top-lit specular frost rim
        static readonly Color GlassRimSoft = new Color32(255, 255, 255, 72);
        static readonly Color GlassRimWarn = new Color32(238, 196, 106, 175);
        static readonly Color GlassRimBad = new Color32(244, 146, 126, 185);
        static readonly Color ShutterTrack = new Color32(255, 255, 255, 96);
        static readonly Color FlashTint = new Color32(136, 216, 158, 210);
        static readonly Color ModalDim = new Color32(0, 0, 0, 158);

        // Concentric Manual | Auto segmented pill metrics
        const float ModePillWidth = 268f;
        const float ModePillHeight = 64f;
        const float ModeThumbInset = 5f;
        const float ModeThumbWidth = 128f;
        const float ModeThumbHeight = ModePillHeight - ModeThumbInset * 2f; // 54 px (concentric!)
        const float ModeThumbOffsetX = (ModePillWidth * 0.5f) - ModeThumbInset - (ModeThumbWidth * 0.5f); // 65 px

        readonly Font font;
        readonly CaptureSprites sprites;
        readonly bool hudLite;
        readonly RectTransform root;
        readonly RectTransform backgroundLayer; // Layer 1-2: edge-to-edge flash + scrims
        readonly RectTransform safe;            // Layer 3-4: Safe Area HUD / Pages
        readonly RectTransform modalLayer;      // Layer 5: Modal Dialog Overlay

        RectTransform screen;
        RectTransform activeModal;
        Action activeModalCancel;
        CameraControls activeCamera;
        MotionHandle modalDimMotion;
        MotionHandle modalCardAlphaMotion;
        MotionHandle modalCardScaleMotion;
        Rect lastSafe;
        Vector2Int lastSize;

        public bool IsModalOpen => activeModal != null;

        public CaptureUi(Canvas canvas, bool hudLite = false)
        {
            this.hudLite = hudLite;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            sprites = hudLite ? null : new CaptureSprites();

            root = Node(canvas.transform, "Capture UI Root");
            Stretch(root);

            backgroundLayer = Node(root, "Layer 1-2 Edge Overlay");
            Stretch(backgroundLayer);

            safe = Node(root, "Layer 3-4 Safe Area");
            Stretch(safe);

            modalLayer = Node(root, "Layer 5 Modal");
            Stretch(modalLayer);

            FitSafeArea();
        }

        public void FitSafeArea()
        {
            var area = Screen.safeArea;
            var size = new Vector2Int(Screen.width, Screen.height);
            if (size.x <= 0 || size.y <= 0 || (area == lastSafe && size == lastSize)) return;
            lastSafe = area;
            lastSize = size;
            safe.anchorMin = new Vector2(area.xMin / size.x, area.yMin / size.y);
            safe.anchorMax = new Vector2(area.xMax / size.x, area.yMax / size.y);
        }

        public RectTransform Page(string title, string subtitle, Action back = null, bool cover = true)
        {
            Reset();
            if (cover)
            {
                var backdrop = Node(backgroundLayer, "Page Backdrop");
                Stretch(backdrop);
                Fill(backdrop, Backdrop);
            }
            var main = Column(screen, "Page", 22, new RectOffset(34, 34, 30, 28));
            Stretch(main);
            if (back != null) Button(main, "Back", back, height: 64);
            Label(main, title, size: 48, bold: true);
            if (!string.IsNullOrEmpty(subtitle)) Label(main, subtitle, size: 24, muted: true);

            var viewport = Node(main, "Scroll Viewport");
            viewport.gameObject.AddComponent<LayoutElement>().flexibleHeight = 1;
            Fill(viewport, Color.clear, raycast: true);
            viewport.gameObject.AddComponent<RectMask2D>();
            var scroll = viewport.gameObject.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.viewport = viewport;

            var content = Column(viewport, "Content", 18, new RectOffset(0, 0, 4, 10));
            content.anchorMin = new Vector2(0, 1);
            content.anchorMax = Vector2.one;
            content.pivot = new Vector2(0.5f, 1);
            content.sizeDelta = Vector2.zero;
            content.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            scroll.content = content;
            return content;
        }

        public Button Button(Transform parent, string label, Action action, bool primary = false,
            bool interactable = true, int height = 78)
        {
            var rect = Node(parent, label);
            AddHeight(rect, height);
            var image = hudLite
                ? Fill(rect, primary ? Accent : Panel, raycast: true)
                : Sliced(rect, sprites.CardBg, primary ? Accent : Panel, raycast: true);
            if (!primary && !hudLite) AddBorderOverlay(rect, sprites.CardBorder, BorderLine);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            button.interactable = interactable;
            var colors = button.colors;
            colors.disabledColor = new Color(0.68f, 0.68f, 0.68f, 0.45f);
            button.colors = colors;
            if (action != null) button.onClick.AddListener(() => action());
            var caption = Caption(rect, label, 28, primary ? OnAccent : Ink, true);
            Stretch(caption.rectTransform, 10);
            caption.alignment = TextAnchor.MiddleCenter;
            return button;
        }

        public Text Label(Transform parent, string text, int size = 26, bool muted = false, bool bold = false) =>
            Caption(parent, text, size, muted ? Muted : Ink, bold);

        public InputField Input(Transform parent, string placeholder, bool password = false, int limit = 100)
        {
            var rect = Node(parent, "Input");
            AddHeight(rect, 82);
            var image = hudLite
                ? Fill(rect, SurfaceNeutral, raycast: true)
                : Sliced(rect, sprites.CardBg, SurfaceNeutral, raycast: true);
            if (!hudLite) AddBorderOverlay(rect, sprites.CardBorder, BorderLine);
            var input = rect.gameObject.AddComponent<InputField>();
            input.targetGraphic = image;
            input.contentType = password ? InputField.ContentType.Password : InputField.ContentType.Standard;
            input.characterLimit = limit;
            var value = Caption(rect, "", 28, Ink, false);
            var hint = Caption(rect, placeholder, 26, Muted, false);
            foreach (var text in new[] { value, hint })
            {
                Stretch(text.rectTransform, 18);
                text.alignment = TextAnchor.MiddleLeft;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
            }
            input.textComponent = value;
            input.placeholder = hint;
            return input;
        }

        public void ShowConfirmDialog(string title, string body, string cancelLabel, string confirmLabel,
            bool warningAccent, Action onConfirm, Action onCancel = null)
        {
            CloseModal();
            activeModal = Node(modalLayer, "Confirm Dialog");
            activeModalCancel = onCancel;
            Stretch(activeModal);

            // Dimmed backdrop blocks all raycasts behind modal (Layer 5)
            var dimImage = Fill(activeModal, new Color(0f, 0f, 0f, 0f), raycast: true);

            var card = Column(activeModal, "Dialog Card", 20, new RectOffset(32, 32, 30, 28));
            card.anchorMin = new Vector2(0.06f, 0.5f);
            card.anchorMax = new Vector2(0.94f, 0.5f);
            card.pivot = new Vector2(0.5f, 0.5f);
            card.sizeDelta = Vector2.zero;
            if (hudLite)
            {
                Fill(card, Panel, raycast: true);
            }
            else
            {
                Sliced(card, sprites.GlassCardBg, GlassModal, raycast: true);
                AddBorderOverlay(card, sprites.GlassCardRim, warningAccent ? GlassRimWarn : GlassRim);
            }
            card.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            var cardGroup = card.gameObject.AddComponent<CanvasGroup>();
            cardGroup.alpha = hudLite ? 1f : 0f;
            card.localScale = hudLite ? Vector3.one : new Vector3(0.92f, 0.92f, 1f);

            var titleText = Caption(card, title, 34, warningAccent ? StatusWarn : Ink, true);
            titleText.alignment = TextAnchor.MiddleLeft;
            var bodyText = Caption(card, body, 25, InkSecondary, false);
            bodyText.alignment = TextAnchor.UpperLeft;
            bodyText.lineSpacing = 1.2f;

            var actions = Row(card, 16);
            var hlg = actions.GetComponent<HorizontalLayoutGroup>();
            hlg.childForceExpandWidth = true;

            var cancelBtn = CreateGlassPillButton(actions, cancelLabel, SurfaceNeutral, Ink, GlassRimSoft,
                78, CloseModal, accentGlass: false);
            cancelBtn.GetComponent<LayoutElement>().flexibleWidth = 1;

            var confirmBtn = CreateGlassPillButton(actions, confirmLabel, warningAccent ? StatusWarn : AccentGlass,
                OnAccent, GlassRimSoft, 78, () =>
                {
                    activeModalCancel = null;
                    CloseModal();
                    onConfirm?.Invoke();
                }, accentGlass: true);
            confirmBtn.GetComponent<LayoutElement>().flexibleWidth = 1;

            if (hudLite)
            {
                dimImage.color = ModalDim;
                return;
            }

            // LitMotion modal glass entrance
            modalDimMotion = LMotion.Create(new Color(0f, 0f, 0f, 0f), ModalDim, 0.16f)
                .WithEase(Ease.OutQuad)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithCancelOnError()
                .Bind(c => { if (dimImage != null) dimImage.color = c; })
                .AddTo(activeModal.gameObject);

            modalCardAlphaMotion = LMotion.Create(0f, 1f, 0.18f)
                .WithEase(Ease.OutQuad)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithCancelOnError()
                .Bind(a => { if (cardGroup != null) cardGroup.alpha = a; })
                .AddTo(card.gameObject);

            modalCardScaleMotion = LMotion.Create(0.92f, 1f, 0.22f)
                .WithEase(Ease.OutBack)
                .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                .WithCancelOnError()
                .Bind(s => { if (card != null) card.localScale = new Vector3(s, s, 1f); })
                .AddTo(card.gameObject);
        }

        public void CloseModal()
        {
            modalDimMotion.TryCancel();
            modalCardAlphaMotion.TryCancel();
            modalCardScaleMotion.TryCancel();
            Action cancel = activeModalCancel;
            activeModalCancel = null;
            if (activeModal == null) return;
            activeModal.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(activeModal.gameObject);
            activeModal = null;
            cancel?.Invoke();
        }

        public sealed class CameraControls
        {
            // Top HUD (Layer 3)
            public RectTransform TrackingIndicatorSlot;
            public Image TrackingDot;
            public Text TelemetryText;
            public Text DurationText;
            public Button FinishButton;
            public CanvasGroup FinishGroup;
            public GameObject StorageBadgeRoot;
            public Image StorageBadgeBorder;
            public Image StorageBadgeIcon;
            public Text StorageBadgeText;

            // Bottom Thumb HUD (Layer 4)
            public GameObject ToastRoot;
            public CanvasGroup ToastGroup;
            public RectTransform ToastCard;
            public Image ToastBorder;
            public Text ToastText;

            public GameObject ResumeBannerRoot;
            public CanvasGroup ResumeBannerGroup;
            public RectTransform ResumeBannerCard;
            public Text ResumeBannerText;
            public Button ResumeButton;
            public Image ResumeButtonBg;
            public Text ResumeButtonText;

            public GameObject ModeSwitcherRoot;
            public CanvasGroup ModeSwitcherGroup;
            public RectTransform ModeThumb;
            public Button ManualTabButton;
            public Text ManualTabText;
            public Button AutoTabButton;
            public Text AutoTabText;

            public Button UndoButton;
            public CanvasGroup UndoGroup;
            public Button ShutterButton;
            public RectTransform ShutterVisual;
            public CanvasGroup ShutterGroup;
            public Image ShutterTrackRing;
            public Image ShutterProgressRing;
            public Image ShutterInnerDisk;
            public Image ShutterStateIcon;
            public Button PointsButton;
            public Image PointsBg;
            public Image PointsIcon;
            public Text PointsLabel;

            // Panah arah di tepi kiri/kanan area aman, tanpa alokasi per frame
            public GameObject DirectionArrowRoot;
            public RectTransform DirectionArrowRect;
            public RectTransform DirectionArrowIconRect;
            public Text DirectionArrowText;

            // Layer 1 & Sprites
            internal Image FlashFrame;
            internal CaptureSprites Sprites;
            internal bool HudLite;

            static readonly Vector2 AnchorLeft = new Vector2(0f, 0.5f);
            static readonly Vector2 AnchorRight = new Vector2(1f, 0.5f);
            static readonly Vector2 PosLeft = new Vector2(52f, 0f);
            static readonly Vector2 PosRight = new Vector2(-52f, 0f);
            static readonly Vector3 FlipLeft = new Vector3(-1f, 1f, 1f);

            // Cached states so repeated UpdateHud() ticks remain idempotent and never restart active LitMotion tweens
            ArrowSide lastArrowSide = ArrowSide.None;
            bool modeInitialized;
            bool lastAutoMode;
            bool lastModeLocked;
            bool shutterModeInitialized;
            ShutterVisualMode lastShutterMode;
            bool pointsInitialized;
            bool lastPointsActive;
            bool lastToastVisible;
            bool lastResumeVisible;
            bool lastResumeStable;
            bool lastShutterPressed;
            float targetAutoProgress = -1f;

            // LitMotion handles
            MotionHandle thumbSlideMotion;
            MotionHandle thumbScaleMotion;
            MotionHandle manualTextMotion;
            MotionHandle autoTextMotion;
            MotionHandle modeAlphaMotion;
            MotionHandle shutterPressMotion;
            MotionHandle shutterTrackMotion;
            MotionHandle shutterDiskMotion;
            MotionHandle shutterIconScaleMotion;
            MotionHandle progressRingMotion;
            MotionHandle flashMotion;
            MotionHandle telemetryPulseMotion;
            MotionHandle toastAlphaMotion;
            MotionHandle toastScaleMotion;
            MotionHandle resumeAlphaMotion;
            MotionHandle resumeScaleMotion;
            MotionHandle pointsBgMotion;
            MotionHandle pointsIconMotion;
            MotionHandle pointsLabelMotion;

            public void CancelAllMotions()
            {
                thumbSlideMotion.TryCancel();
                thumbScaleMotion.TryCancel();
                manualTextMotion.TryCancel();
                autoTextMotion.TryCancel();
                modeAlphaMotion.TryCancel();
                shutterPressMotion.TryCancel();
                shutterTrackMotion.TryCancel();
                shutterDiskMotion.TryCancel();
                shutterIconScaleMotion.TryCancel();
                progressRingMotion.TryCancel();
                flashMotion.TryCancel();
                telemetryPulseMotion.TryCancel();
                toastAlphaMotion.TryCancel();
                toastScaleMotion.TryCancel();
                resumeAlphaMotion.TryCancel();
                resumeScaleMotion.TryCancel();
                pointsBgMotion.TryCancel();
                pointsIconMotion.TryCancel();
                pointsLabelMotion.TryCancel();
            }

            public void SetDirectionArrow(ArrowSide side)
            {
                if (DirectionArrowRoot == null || lastArrowSide == side) return;
                lastArrowSide = side;
                if (side == ArrowSide.None)
                {
                    DirectionArrowRoot.SetActive(false);
                    return;
                }
                bool left = side == ArrowSide.Left;
                DirectionArrowRect.anchorMin = left ? AnchorLeft : AnchorRight;
                DirectionArrowRect.anchorMax = left ? AnchorLeft : AnchorRight;
                DirectionArrowRect.anchoredPosition = left ? PosLeft : PosRight;
                if (DirectionArrowIconRect != null)
                    DirectionArrowIconRect.localScale = left ? FlipLeft : Vector3.one;
                if (DirectionArrowText != null)
                    DirectionArrowText.text = left ? "<" : ">";
                DirectionArrowRoot.SetActive(true);
            }

            public void SetTrackingIndicator(TrackingIndicatorLevel level)
            {
                if (TrackingDot == null) return;
                TrackingDot.color = level switch
                {
                    TrackingIndicatorLevel.Ok => StatusOk,
                    TrackingIndicatorLevel.Warning => StatusWarn,
                    _ => StatusBad,
                };
            }

            public void SetStorageAlert(StorageAlertLevel level, string message)
            {
                if (StorageBadgeRoot == null) return;
                bool visible = level != StorageAlertLevel.None && !string.IsNullOrEmpty(message);
                StorageBadgeRoot.SetActive(visible);
                if (!visible) return;
                Color tone = level == StorageAlertLevel.Critical ? StatusBad : StatusWarn;
                if (StorageBadgeBorder != null)
                    StorageBadgeBorder.color = level == StorageAlertLevel.Critical ? GlassRimBad : GlassRimWarn;
                if (StorageBadgeIcon != null) StorageBadgeIcon.color = tone;
                StorageBadgeText.color = tone;
                StorageBadgeText.text = message;
            }

            public void SetToast(string message, bool warning)
            {
                if (ToastRoot == null) return;
                bool visible = !string.IsNullOrEmpty(message);
                if (!visible)
                {
                    if (lastToastVisible)
                    {
                        lastToastVisible = false;
                        toastAlphaMotion.TryCancel();
                        toastScaleMotion.TryCancel();
                        ToastRoot.SetActive(false);
                    }
                    return;
                }

                ToastText.text = message;
                ToastText.color = warning ? StatusWarn : Ink;
                if (ToastBorder != null) ToastBorder.color = warning ? GlassRimWarn : GlassRim;

                if (!lastToastVisible)
                {
                    lastToastVisible = true;
                    ToastRoot.SetActive(true);
                    if (HudLite)
                    {
                        ToastGroup.alpha = 1f;
                        ToastCard.localScale = Vector3.one;
                        return;
                    }
                    toastAlphaMotion.TryCancel();
                    toastScaleMotion.TryCancel();
                    ToastGroup.alpha = 0f;
                    ToastCard.localScale = new Vector3(0.95f, 0.95f, 1f);

                    toastAlphaMotion = LMotion.Create(0f, 1f, 0.16f)
                        .WithEase(Ease.OutQuad)
                        .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                        .WithCancelOnError()
                        .Bind(a => { if (ToastGroup != null) ToastGroup.alpha = a; })
                        .AddTo(ToastRoot);

                    toastScaleMotion = LMotion.Create(0.95f, 1f, 0.20f)
                        .WithEase(Ease.OutCubic)
                        .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                        .WithCancelOnError()
                        .Bind(s => { if (ToastCard != null) ToastCard.localScale = new Vector3(s, s, 1f); })
                        .AddTo(ToastRoot);
                }
            }

            public void SetResumeBanner(bool visible, bool isStable, bool recordingMap, bool hasEarlierMapPhotos)
            {
                if (ResumeBannerRoot == null) return;
                if (!visible)
                {
                    if (lastResumeVisible)
                    {
                        lastResumeVisible = false;
                        resumeAlphaMotion.TryCancel();
                        resumeScaleMotion.TryCancel();
                        ResumeBannerRoot.SetActive(false);
                    }
                    return;
                }

                string message = CaptureHudPolicy.ResumeBannerMessage(isStable, recordingMap, hasEarlierMapPhotos);
                if (ResumeBannerText.text != message) ResumeBannerText.text = message;
                bool becameVisible = !lastResumeVisible;
                if (becameVisible || lastResumeStable != isStable)
                {
                    lastResumeStable = isStable;
                    ResumeButton.interactable = isStable;
                    ResumeButtonBg.color = isStable ? AccentGlass : SurfaceNeutral;
                    ResumeButtonText.color = isStable ? OnAccent : Muted;
                    ResumeButtonText.text = isStable ? "Resume Segment" : "Stabilizing...";
                }

                if (becameVisible)
                {
                    lastResumeVisible = true;
                    ResumeBannerRoot.SetActive(true);
                    if (HudLite)
                    {
                        ResumeBannerGroup.alpha = 1f;
                        ResumeBannerCard.localScale = Vector3.one;
                        return;
                    }
                    resumeAlphaMotion.TryCancel();
                    resumeScaleMotion.TryCancel();
                    ResumeBannerGroup.alpha = 0f;
                    ResumeBannerCard.localScale = new Vector3(0.95f, 0.95f, 1f);

                    resumeAlphaMotion = LMotion.Create(0f, 1f, 0.18f)
                        .WithEase(Ease.OutQuad)
                        .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                        .WithCancelOnError()
                        .Bind(a => { if (ResumeBannerGroup != null) ResumeBannerGroup.alpha = a; })
                        .AddTo(ResumeBannerRoot);

                    resumeScaleMotion = LMotion.Create(0.95f, 1f, 0.24f)
                        .WithEase(Ease.OutCubic)
                        .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                        .WithCancelOnError()
                        .Bind(s => { if (ResumeBannerCard != null) ResumeBannerCard.localScale = new Vector3(s, s, 1f); })
                        .AddTo(ResumeBannerRoot);
                }
            }

            public void SetModeSwitcher(bool visible, bool autoMode, bool locked)
            {
                if (ModeSwitcherRoot == null) return;
                ModeSwitcherRoot.SetActive(visible);
                if (!visible) return;

                ModeSwitcherGroup.interactable = !locked;
                ModeSwitcherGroup.blocksRaycasts = !locked;

                float targetX = autoMode ? ModeThumbOffsetX : -ModeThumbOffsetX;
                Color targetManualCol = autoMode ? InkSecondary : OnAccent;
                Color targetAutoCol = autoMode ? OnAccent : InkSecondary;
                float targetAlpha = locked ? 0.44f : 1f;

                if (!modeInitialized)
                {
                    modeInitialized = true;
                    lastAutoMode = autoMode;
                    lastModeLocked = locked;
                    ModeThumb.anchoredPosition = new Vector2(targetX, 0f);
                    ModeThumb.localScale = Vector3.one;
                    ManualTabText.color = targetManualCol;
                    AutoTabText.color = targetAutoCol;
                    ModeSwitcherGroup.alpha = targetAlpha;
                    return;
                }

                if (lastModeLocked != locked)
                {
                    lastModeLocked = locked;
                    if (HudLite)
                    {
                        ModeSwitcherGroup.alpha = targetAlpha;
                    }
                    else
                    {
                        modeAlphaMotion.TryCancel();
                        modeAlphaMotion = LMotion.Create(ModeSwitcherGroup.alpha, targetAlpha, 0.18f)
                            .WithEase(Ease.OutQuad)
                            .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                            .WithCancelOnError()
                            .Bind(a => { if (ModeSwitcherGroup != null) ModeSwitcherGroup.alpha = a; })
                            .AddTo(ModeSwitcherRoot);
                    }
                }

                if (lastAutoMode == autoMode) return;
                lastAutoMode = autoMode;

                if (HudLite)
                {
                    ModeThumb.anchoredPosition = new Vector2(targetX, 0f);
                    ModeThumb.localScale = Vector3.one;
                    ManualTabText.color = targetManualCol;
                    AutoTabText.color = targetAutoCol;
                    return;
                }

                // Buttery iOS-style LitMotion capsule slide + subtle liquid settle + label color cross-fade
                thumbSlideMotion.TryCancel();
                thumbScaleMotion.TryCancel();
                manualTextMotion.TryCancel();
                autoTextMotion.TryCancel();

                float startX = ModeThumb.anchoredPosition.x;
                thumbSlideMotion = LMotion.Create(startX, targetX, 0.26f)
                    .WithEase(Ease.OutExpo)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(x => { if (ModeThumb != null) ModeThumb.anchoredPosition = new Vector2(x, 0f); })
                    .AddTo(ModeThumb.gameObject);

                thumbScaleMotion = LMotion.Create(0.95f, 1f, 0.24f)
                    .WithEase(Ease.OutBack)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(s => { if (ModeThumb != null) ModeThumb.localScale = new Vector3(s, s, 1f); })
                    .AddTo(ModeThumb.gameObject);

                manualTextMotion = LMotion.Create(ManualTabText.color, targetManualCol, 0.18f)
                    .WithEase(Ease.OutQuad)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(c => { if (ManualTabText != null) ManualTabText.color = c; })
                    .AddTo(ManualTabText.gameObject);

                autoTextMotion = LMotion.Create(AutoTabText.color, targetAutoCol, 0.18f)
                    .WithEase(Ease.OutQuad)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(c => { if (AutoTabText != null) AutoTabText.color = c; })
                    .AddTo(AutoTabText.gameObject);
            }

            public void SetShutterState(ShutterVisualMode mode, float autoProgress, bool interactable)
            {
                if (ShutterButton == null) return;
                ShutterButton.interactable = interactable;
                ShutterGroup.alpha = mode == ShutterVisualMode.Locked ? 0.46f : (interactable ? 1f : 0.68f);

                bool showProgress = mode == ShutterVisualMode.AutoActive;
                if (ShutterProgressRing.gameObject.activeSelf != showProgress)
                {
                    ShutterProgressRing.gameObject.SetActive(showProgress);
                    if (!showProgress)
                    {
                        progressRingMotion.TryCancel();
                        targetAutoProgress = -1f;
                    }
                }
                if (showProgress) SetAutoProgress(autoProgress);

                if (shutterModeInitialized && lastShutterMode == mode) return;
                bool animate = shutterModeInitialized;
                shutterModeInitialized = true;
                lastShutterMode = mode;

                Color targetTrack;
                Color targetDisk;
                bool showIcon;
                Sprite iconSprite = null;
                Color iconColor = OnAccent;

                switch (mode)
                {
                    case ShutterVisualMode.Manual:
                        targetTrack = new Color32(240, 245, 241, 198);
                        targetDisk = Ink;
                        showIcon = false;
                        break;
                    case ShutterVisualMode.AutoActive:
                        targetTrack = ShutterTrack;
                        targetDisk = AccentGlass;
                        showIcon = true;
                        iconSprite = Sprites?.IconPause;
                        iconColor = OnAccent;
                        ShutterProgressRing.color = AccentBright;
                        break;
                    case ShutterVisualMode.AutoPaused:
                        targetTrack = Accent;
                        targetDisk = GlassElevated;
                        showIcon = true;
                        iconSprite = Sprites?.IconPlay;
                        iconColor = AccentBright;
                        break;
                    default: // Locked
                        targetTrack = ShutterTrack;
                        targetDisk = GlassElevated;
                        showIcon = true;
                        iconSprite = Sprites?.IconLock;
                        iconColor = Ink;
                        break;
                }

                ShutterStateIcon.gameObject.SetActive(showIcon && iconSprite != null);
                if (showIcon && iconSprite != null)
                {
                    ShutterStateIcon.sprite = iconSprite;
                    ShutterStateIcon.color = iconColor;
                }

                if (!animate || HudLite)
                {
                    ShutterTrackRing.color = targetTrack;
                    ShutterInnerDisk.color = targetDisk;
                    ShutterStateIcon.rectTransform.localScale = Vector3.one;
                    return;
                }

                shutterTrackMotion.TryCancel();
                shutterDiskMotion.TryCancel();
                shutterIconScaleMotion.TryCancel();

                shutterTrackMotion = LMotion.Create(ShutterTrackRing.color, targetTrack, 0.20f)
                    .WithEase(Ease.OutQuad)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(c => { if (ShutterTrackRing != null) ShutterTrackRing.color = c; })
                    .AddTo(ShutterTrackRing.gameObject);

                shutterDiskMotion = LMotion.Create(ShutterInnerDisk.color, targetDisk, 0.20f)
                    .WithEase(Ease.OutQuad)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(c => { if (ShutterInnerDisk != null) ShutterInnerDisk.color = c; })
                    .AddTo(ShutterInnerDisk.gameObject);

                if (showIcon)
                {
                    ShutterStateIcon.rectTransform.localScale = new Vector3(0.62f, 0.62f, 1f);
                    shutterIconScaleMotion = LMotion.Create(0.62f, 1f, 0.22f)
                        .WithEase(Ease.OutBack)
                        .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                        .WithCancelOnError()
                        .Bind(s =>
                        {
                            if (ShutterStateIcon != null)
                                ShutterStateIcon.rectTransform.localScale = new Vector3(s, s, 1f);
                        })
                        .AddTo(ShutterStateIcon.gameObject);
                }
            }

            public void SetAutoProgress(float progress)
            {
                if (ShutterProgressRing == null || !ShutterProgressRing.gameObject.activeSelf) return;
                float clamped = Mathf.Clamp01(progress);
                if (Mathf.Abs(clamped - targetAutoProgress) < 0.008f) return;

                float current = ShutterProgressRing.fillAmount;
                targetAutoProgress = clamped;
                progressRingMotion.TryCancel();

                // Snap immediately on fresh reset after a photo, glide smoothly while moving/turning
                if (HudLite || clamped < current - 0.35f)
                {
                    ShutterProgressRing.fillAmount = clamped;
                    return;
                }

                progressRingMotion = LMotion.Create(current, clamped, 0.14f)
                    .WithEase(Ease.OutQuad)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(f => { if (ShutterProgressRing != null) ShutterProgressRing.fillAmount = f; })
                    .AddTo(ShutterProgressRing.gameObject);
            }

            public void SetPointsActive(bool active)
            {
                if (PointsBg == null) return;
                Color bg = active ? AccentGlass : GlassSurface;
                Color icon = active ? OnAccent : Ink;
                Color label = active ? AccentBright : InkSecondary;

                if (!pointsInitialized)
                {
                    pointsInitialized = true;
                    lastPointsActive = active;
                    PointsBg.color = bg;
                    if (PointsIcon != null) PointsIcon.color = icon;
                    PointsLabel.color = label;
                    return;
                }

                if (lastPointsActive == active) return;
                lastPointsActive = active;

                if (HudLite)
                {
                    PointsBg.color = bg;
                    if (PointsIcon != null) PointsIcon.color = icon;
                    PointsLabel.color = label;
                    return;
                }

                pointsBgMotion.TryCancel();
                pointsIconMotion.TryCancel();
                pointsLabelMotion.TryCancel();

                pointsBgMotion = LMotion.Create(PointsBg.color, bg, 0.18f)
                    .WithEase(Ease.OutQuad)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(c => { if (PointsBg != null) PointsBg.color = c; })
                    .AddTo(PointsBg.gameObject);

                pointsIconMotion = LMotion.Create(PointsIcon.color, icon, 0.18f)
                    .WithEase(Ease.OutQuad)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(c => { if (PointsIcon != null) PointsIcon.color = c; })
                    .AddTo(PointsIcon.gameObject);

                pointsLabelMotion = LMotion.Create(PointsLabel.color, label, 0.18f)
                    .WithEase(Ease.OutQuad)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(c => { if (PointsLabel != null) PointsLabel.color = c; })
                    .AddTo(PointsLabel.gameObject);
            }

            public void SetUndoEnabled(bool enabled)
            {
                if (UndoButton == null) return;
                UndoButton.interactable = enabled;
                UndoGroup.alpha = enabled ? 1f : 0.38f;
            }

            public void SetFinishEnabled(bool enabled)
            {
                if (FinishButton == null) return;
                FinishButton.interactable = enabled;
                FinishGroup.alpha = enabled ? 1f : 0.42f;
            }

            public void TriggerCaptureFeedback()
            {
                if (HudLite) return;
                if (FlashFrame != null)
                {
                    flashMotion.TryCancel();
                    FlashFrame.gameObject.SetActive(true);
                    FlashFrame.color = FlashTint;
                    var fadeEnd = new Color(FlashTint.r, FlashTint.g, FlashTint.b, 0f);
                    flashMotion = LMotion.Create(FlashTint, fadeEnd, 0.14f)
                        .WithEase(Ease.OutQuad)
                        .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                        .WithCancelOnError()
                        .WithOnComplete(() => { if (FlashFrame != null) FlashFrame.gameObject.SetActive(false); })
                        .Bind(c => { if (FlashFrame != null) FlashFrame.color = c; })
                        .AddTo(FlashFrame.gameObject);
                }

                if (TelemetryText != null)
                {
                    telemetryPulseMotion.TryCancel();
                    TelemetryText.rectTransform.localScale = new Vector3(1.09f, 1.09f, 1f);
                    telemetryPulseMotion = LMotion.Create(1.09f, 1f, 0.20f)
                        .WithEase(Ease.OutBack)
                        .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                        .WithCancelOnError()
                        .Bind(s =>
                        {
                            if (TelemetryText != null)
                                TelemetryText.rectTransform.localScale = new Vector3(s, s, 1f);
                        })
                        .AddTo(TelemetryText.gameObject);
                }
            }

            internal void SetShutterPressed(bool pressed)
            {
                bool activePress = pressed && ShutterButton != null && ShutterButton.interactable;
                if (lastShutterPressed == activePress || ShutterVisual == null) return;
                lastShutterPressed = activePress;

                if (HudLite)
                {
                    ShutterVisual.localScale = Vector3.one;
                    return;
                }

                shutterPressMotion.TryCancel();
                float current = ShutterVisual.localScale.x;
                float target = activePress ? 0.90f : 1f;
                float duration = activePress ? 0.08f : 0.24f;
                Ease ease = activePress ? Ease.OutQuad : Ease.OutBack;

                shutterPressMotion = LMotion.Create(current, target, duration)
                    .WithEase(ease)
                    .WithScheduler(MotionScheduler.UpdateIgnoreTimeScale)
                    .WithCancelOnError()
                    .Bind(s => { if (ShutterVisual != null) ShutterVisual.localScale = new Vector3(s, s, 1f); })
                    .AddTo(ShutterVisual.gameObject);
            }
        }

        public CameraControls CameraPage(bool test, Action onExit, Action onUndo, Action onShutter, Action onFinish,
            Action onSelectManual, Action onSelectAuto, Action onTogglePoints, Action onResume)
        {
            Reset();

            var controls = new CameraControls { Sprites = sprites, HudLite = hudLite };
            activeCamera = controls;

            if (!hudLite)
            {
                // Layer 1: Thin screen-edge capture flash (~140 ms LitMotion fade), raycastTarget = false
                var flashGo = Node(backgroundLayer, "Layer 1 Flash Frame");
                Stretch(flashGo);
                controls.FlashFrame = Sliced(flashGo, sprites.FlashBorder, FlashTint, raycast: false);
                controls.FlashFrame.gameObject.SetActive(false);

                // Layer 2: Edge-to-edge top & bottom gradient scrims, raycastTarget = false
                var topScrim = Node(backgroundLayer, "Layer 2 Top Scrim");
                topScrim.anchorMin = new Vector2(0, 1);
                topScrim.anchorMax = new Vector2(1, 1);
                topScrim.pivot = new Vector2(0.5f, 1);
                topScrim.sizeDelta = new Vector2(0, 220);
                FullImage(topScrim, sprites.TopScrim, Color.white, raycast: false);

                var bottomScrim = Node(backgroundLayer, "Layer 2 Bottom Scrim");
                bottomScrim.anchorMin = new Vector2(0, 0);
                bottomScrim.anchorMax = new Vector2(1, 0);
                bottomScrim.pivot = new Vector2(0.5f, 0);
                bottomScrim.sizeDelta = new Vector2(0, 380);
                FullImage(bottomScrim, sprites.BottomScrim, Color.white, raycast: false);
            }

            // Layer 3: Safe Area Top HUD (Glass Exit 44dp | Glass Telemetry Pill + Rive Slot | Glass Done/Upload + Storage)
            var topZone = Column(screen, "Layer 3 Top Zone", 12, new RectOffset(20, 20, 14, 0));
            topZone.anchorMin = new Vector2(0, 1);
            topZone.anchorMax = new Vector2(1, 1);
            topZone.pivot = new Vector2(0.5f, 1);
            topZone.sizeDelta = Vector2.zero;
            var topZoneVlg = topZone.GetComponent<VerticalLayoutGroup>();
            topZoneVlg.childAlignment = TextAnchor.UpperCenter;
            topZoneVlg.childForceExpandWidth = true;
            topZone.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var topBar = Row(topZone, 12);
            topBar.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            var topBarLe = topBar.gameObject.AddComponent<LayoutElement>();
            topBarLe.minHeight = 92;

            // Left: iOS Glass circular exit button (44 dp = 88 px at 720p)
            CreateGlassCircleButton(topBar, "Exit", sprites?.IconClose, 88, 34, GlassSurface, Ink, GlassRim, onExit);

            // Center: Floating iOS Glass Telemetry Pill (uniform PPU scale -> exact 1:1 semicircular ends at 88 px)
            var telemetryPill = Column(topBar, "Telemetry Pill", 4, new RectOffset(18, 18, 10, 10));
            var pillLe = telemetryPill.gameObject.AddComponent<LayoutElement>();
            pillLe.flexibleWidth = 1;
            pillLe.minWidth = 220;
            pillLe.minHeight = 88;
            telemetryPill.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            if (hudLite)
            {
                Fill(telemetryPill, Panel, raycast: false);
            }
            else
            {
                SlicedPill(telemetryPill, sprites.GlassPillBg, GlassSurface, 88f, raycast: false);
                AddPillRimOverlay(telemetryPill, sprites.GlassPillRim, GlassRim, 88f);
            }

            var line1 = Row(telemetryPill, 10);
            line1.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;

            // Dedicated TrackingIndicatorSlot for future Rive .riv animation per CLAUDE.md
            var slot = Node(line1, "TrackingIndicatorSlot");
            var slotLe = slot.gameObject.AddComponent<LayoutElement>();
            slotLe.minWidth = 18;
            slotLe.preferredWidth = 18;
            slotLe.minHeight = 18;
            slotLe.preferredHeight = 18;
            controls.TrackingIndicatorSlot = slot;
            var dotGo = Node(slot, "TrackingDot");
            dotGo.anchorMin = dotGo.anchorMax = new Vector2(0.5f, 0.5f);
            dotGo.sizeDelta = new Vector2(16, 16);
            controls.TrackingDot = hudLite
                ? Fill(dotGo, StatusWarn, raycast: false)
                : FullImage(dotGo, sprites.CircleFill, StatusWarn, raycast: false);

            controls.TelemetryText = Caption(line1, "", 23, Ink, true);
            controls.TelemetryText.alignment = TextAnchor.MiddleCenter;
            controls.TelemetryText.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (!hudLite) AddLegibilityShadow(controls.TelemetryText);

            controls.DurationText = Caption(telemetryPill, "00:00:00", 20, InkSecondary, false);
            controls.DurationText.alignment = TextAnchor.MiddleCenter;
            controls.DurationText.horizontalOverflow = HorizontalWrapMode.Overflow;
            if (!hudLite) AddLegibilityShadow(controls.DurationText);

            // Right: Done / Upload Glass Accent Pill (42 dp = 84 px height)
            controls.FinishButton = CreateGlassPillButton(topBar, test ? "Upload" : "Done", AccentGlass, OnAccent,
                GlassRimSoft, 84, onFinish, minWidth: 128, fontSize: 24, accentGlass: true);
            controls.FinishGroup = controls.FinishButton.gameObject.AddComponent<CanvasGroup>();

            // Dynamic Storage Alert Glass Badge (hidden unless < 5 GiB)
            var storageWrap = CenterWrap(topZone, "Storage Wrap");
            var storagePill = Row(storageWrap, 10);
            storagePill.name = "Storage Badge";
            var spHlg = storagePill.GetComponent<HorizontalLayoutGroup>();
            spHlg.padding = new RectOffset(20, 20, 10, 10);
            spHlg.childAlignment = TextAnchor.MiddleCenter;
            if (hudLite)
            {
                Fill(storagePill, Panel, raycast: false);
            }
            else
            {
                SlicedPill(storagePill, sprites.GlassPillBg, GlassElevated, 50f, raycast: false);
                controls.StorageBadgeBorder = AddPillRimOverlay(storagePill, sprites.GlassPillRim, GlassRimWarn, 50f);
                var sIcon = Node(storagePill, "Storage Icon");
                var sIconLe = sIcon.gameObject.AddComponent<LayoutElement>();
                sIconLe.minWidth = sIconLe.preferredWidth = 24;
                sIconLe.minHeight = sIconLe.preferredHeight = 24;
                controls.StorageBadgeIcon = FullImage(sIcon, sprites.IconAlert, StatusWarn, raycast: false);
            }
            controls.StorageBadgeText = Caption(storagePill, "", 22, StatusWarn, true);
            controls.StorageBadgeRoot = storageWrap.gameObject;
            controls.StorageBadgeRoot.SetActive(false);

            // Layer 4: Safe Area Bottom Thumb HUD (Toast -> Resume Banner -> Concentric Glass Mode Switcher -> 3-Col Controls)
            var bottomZone = Column(screen, "Layer 4 Bottom Zone", 18, new RectOffset(22, 22, 0, 22));
            bottomZone.anchorMin = new Vector2(0, 0);
            bottomZone.anchorMax = new Vector2(1, 0);
            bottomZone.pivot = new Vector2(0.5f, 0);
            bottomZone.sizeDelta = Vector2.zero;
            var bottomZoneVlg = bottomZone.GetComponent<VerticalLayoutGroup>();
            bottomZoneVlg.childAlignment = TextAnchor.LowerCenter;
            bottomZoneVlg.childForceExpandWidth = true;
            bottomZone.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            // Glass Micro-Toast Pill
            var toastWrap = CenterWrap(bottomZone, "Toast Wrap");
            var toast = Row(toastWrap, 8);
            toast.name = "Micro Toast";
            var toastHlg = toast.GetComponent<HorizontalLayoutGroup>();
            toastHlg.padding = new RectOffset(22, 22, 12, 12);
            toastHlg.childAlignment = TextAnchor.MiddleCenter;
            if (hudLite)
            {
                Fill(toast, Panel, raycast: false);
            }
            else
            {
                SlicedPill(toast, sprites.GlassPillBg, GlassElevated, 52f, raycast: false);
                controls.ToastBorder = AddPillRimOverlay(toast, sprites.GlassPillRim, GlassRim, 52f);
            }
            controls.ToastText = Caption(toast, "", 22, StatusWarn, true);
            controls.ToastText.alignment = TextAnchor.MiddleCenter;
            controls.ToastCard = toast;
            controls.ToastGroup = toastWrap.gameObject.AddComponent<CanvasGroup>();
            controls.ToastRoot = toastWrap.gameObject;
            controls.ToastRoot.SetActive(false);

            // Glass Action Banner: Resume Segment (placed directly above mode switcher in thumb zone)
            var resumeBanner = Column(bottomZone, "Resume Segment Banner", 14, new RectOffset(24, 24, 18, 18));
            resumeBanner.GetComponent<VerticalLayoutGroup>().childAlignment = TextAnchor.MiddleCenter;
            if (hudLite)
            {
                Fill(resumeBanner, Panel, raycast: true);
            }
            else
            {
                Sliced(resumeBanner, sprites.GlassCardBg, GlassElevated, raycast: true);
                AddBorderOverlay(resumeBanner, sprites.GlassCardRim, GlassRimWarn);
            }
            controls.ResumeBannerText = Caption(resumeBanner, "", 23, StatusWarn, true);
            controls.ResumeBannerText.alignment = TextAnchor.MiddleCenter;
            controls.ResumeButton = CreateGlassPillButton(resumeBanner, "Resume Segment", AccentGlass, OnAccent,
                GlassRimSoft, 74, onResume, minWidth: 280, fontSize: 25, accentGlass: true);
            controls.ResumeButtonBg = (Image)controls.ResumeButton.targetGraphic;
            controls.ResumeButtonText = controls.ResumeButton.GetComponentInChildren<Text>();
            controls.ResumeBannerCard = resumeBanner;
            controls.ResumeBannerGroup = resumeBanner.gameObject.AddComponent<CanvasGroup>();
            controls.ResumeBannerRoot = resumeBanner.gameObject;
            controls.ResumeBannerRoot.SetActive(false);

            // Concentric iOS Glass Sliding Mode Switcher (Manual | Auto)
            var switcherWrap = CenterWrap(bottomZone, "Mode Switcher Wrap");
            var switcher = Node(switcherWrap, "Mode Switcher");
            var swLe = switcher.gameObject.AddComponent<LayoutElement>();
            swLe.minWidth = swLe.preferredWidth = ModePillWidth;
            swLe.minHeight = swLe.preferredHeight = ModePillHeight;
            if (hudLite)
            {
                Fill(switcher, Panel, raycast: true);
            }
            else
            {
                FullImage(switcher, sprites.GlassModeOuterBg, GlassSurface, raycast: true);
                var swRim = Node(switcher, "Rim");
                swRim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                Stretch(swRim);
                FullImage(swRim, sprites.GlassModeOuterRim, GlassRim, raycast: false);
            }
            controls.ModeSwitcherRoot = switcherWrap.gameObject;
            controls.ModeSwitcherGroup = switcher.gameObject.AddComponent<CanvasGroup>();

            // Concentric sliding glass thumb behind the two transparent tabs
            var thumb = Node(switcher, "Sliding Thumb");
            thumb.anchorMin = thumb.anchorMax = new Vector2(0.5f, 0.5f);
            thumb.pivot = new Vector2(0.5f, 0.5f);
            thumb.sizeDelta = new Vector2(ModeThumbWidth, ModeThumbHeight);
            thumb.anchoredPosition = new Vector2(-ModeThumbOffsetX, 0f);
            if (hudLite)
            {
                Fill(thumb, Accent, raycast: false);
            }
            else
            {
                FullImage(thumb, sprites.GlassModeThumbBg, AccentGlass, raycast: false);
                var thumbRim = Node(thumb, "Rim");
                thumbRim.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
                Stretch(thumbRim);
                FullImage(thumbRim, sprites.GlassModeThumbRim, GlassRimSoft, raycast: false);
            }
            controls.ModeThumb = thumb;

            // Left half: Manual hit button + label
            var manualGo = Node(switcher, "Manual Tab");
            manualGo.anchorMin = new Vector2(0f, 0f);
            manualGo.anchorMax = new Vector2(0.5f, 1f);
            manualGo.offsetMin = Vector2.zero;
            manualGo.offsetMax = Vector2.zero;
            var manualHit = Fill(manualGo, Color.clear, raycast: true);
            controls.ManualTabButton = manualGo.gameObject.AddComponent<Button>();
            controls.ManualTabButton.targetGraphic = manualHit;
            controls.ManualTabButton.transition = Selectable.Transition.None;
            if (onSelectManual != null) controls.ManualTabButton.onClick.AddListener(() => onSelectManual());
            controls.ManualTabText = Caption(manualGo, "Manual", 23, OnAccent, true);
            Stretch(controls.ManualTabText.rectTransform);
            controls.ManualTabText.alignment = TextAnchor.MiddleCenter;

            // Right half: Auto hit button + label
            var autoGo = Node(switcher, "Auto Tab");
            autoGo.anchorMin = new Vector2(0.5f, 0f);
            autoGo.anchorMax = new Vector2(1f, 1f);
            autoGo.offsetMin = Vector2.zero;
            autoGo.offsetMax = Vector2.zero;
            var autoHit = Fill(autoGo, Color.clear, raycast: true);
            controls.AutoTabButton = autoGo.gameObject.AddComponent<Button>();
            controls.AutoTabButton.targetGraphic = autoHit;
            controls.AutoTabButton.transition = Selectable.Transition.None;
            if (onSelectAuto != null) controls.AutoTabButton.onClick.AddListener(() => onSelectAuto());
            controls.AutoTabText = Caption(autoGo, "Auto", 23, InkSecondary, true);
            Stretch(controls.AutoTabText.rectTransform);
            controls.AutoTabText.alignment = TextAnchor.MiddleCenter;

            // Spacer 8 px so mode switcher sits comfortably above shutter
            var gap = Node(bottomZone, "Mode Gap");
            gap.gameObject.AddComponent<LayoutElement>().minHeight = 8;
            gap.gameObject.SetActive(!test);

            // 3-Column Symmetric Action Row: Undo 1 (48dp) | Double-Ring Shutter (76dp) | Points (48dp)
            var actions = Row(bottomZone, 0);
            actions.name = "Primary Actions";
            var actHlg = actions.GetComponent<HorizontalLayoutGroup>();
            actHlg.childAlignment = TextAnchor.MiddleCenter;
            actHlg.childForceExpandWidth = true;

            // Left Column: Glass Undo 1
            var leftCol = Column(actions, "Undo Column", 10, new RectOffset(0, 0, 0, 0));
            var leftVlg = leftCol.GetComponent<VerticalLayoutGroup>();
            leftVlg.childAlignment = TextAnchor.MiddleCenter;
            leftVlg.childForceExpandWidth = false;
            leftCol.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            controls.UndoButton = CreateGlassCircleButton(leftCol, "Undo 1", sprites?.IconUndo, 96, 40,
                GlassSurface, Ink, GlassRim, onUndo);
            controls.UndoGroup = leftCol.gameObject.AddComponent<CanvasGroup>();
            var undoLabel = Caption(leftCol, "Undo 1", 21, InkSecondary, true);
            undoLabel.alignment = TextAnchor.MiddleCenter;
            if (!hudLite) AddLegibilityShadow(undoLabel);

            // Center Column: Double-Ring Adaptive Shutter (76 dp = 152 px)
            var centerCol = Column(actions, "Shutter Column", 0, new RectOffset(0, 0, 0, 0));
            var centerVlg = centerCol.GetComponent<VerticalLayoutGroup>();
            centerVlg.childAlignment = TextAnchor.MiddleCenter;
            centerVlg.childForceExpandWidth = false;
            centerCol.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;

            var shutterRoot = Node(centerCol, "Shutter Button");
            var shutterLe = shutterRoot.gameObject.AddComponent<LayoutElement>();
            shutterLe.minWidth = shutterLe.preferredWidth = 152;
            shutterLe.minHeight = shutterLe.preferredHeight = 152;
            var hitTarget = Fill(shutterRoot, Color.clear, raycast: true);
            controls.ShutterButton = shutterRoot.gameObject.AddComponent<Button>();
            controls.ShutterButton.targetGraphic = hitTarget;
            controls.ShutterButton.transition = Selectable.Transition.None;
            if (onShutter != null) controls.ShutterButton.onClick.AddListener(() => onShutter());
            controls.ShutterGroup = shutterRoot.gameObject.AddComponent<CanvasGroup>();

            var pressTracker = shutterRoot.gameObject.AddComponent<ShutterPressTracker>();
            pressTracker.OnPressChanged = pressed => controls.SetShutterPressed(pressed);

            var visual = Node(shutterRoot, "Shutter Visual");
            Stretch(visual);
            controls.ShutterVisual = visual;

            // Outer track ring
            var trackGo = Node(visual, "Track Ring");
            Stretch(trackGo);
            controls.ShutterTrackRing = hudLite
                ? Fill(trackGo, ShutterTrack, raycast: false)
                : FullImage(trackGo, sprites.ShutterRing, ShutterTrack, raycast: false);

            // Outer radial 360 progress ring (AutoActive)
            var progGo = Node(visual, "Progress Ring");
            Stretch(progGo);
            controls.ShutterProgressRing = hudLite
                ? Fill(progGo, AccentBright, raycast: false)
                : FullImage(progGo, sprites.ShutterRing, AccentBright, raycast: false);
            controls.ShutterProgressRing.type = Image.Type.Filled;
            controls.ShutterProgressRing.fillMethod = Image.FillMethod.Radial360;
            controls.ShutterProgressRing.fillOrigin = (int)Image.Origin360.Top;
            controls.ShutterProgressRing.fillClockwise = true;
            controls.ShutterProgressRing.fillAmount = 0f;
            controls.ShutterProgressRing.gameObject.SetActive(false);

            // Inner circular shutter disk (114 px inside 152 px ring)
            var diskGo = Node(visual, "Inner Disk");
            diskGo.anchorMin = diskGo.anchorMax = new Vector2(0.5f, 0.5f);
            diskGo.sizeDelta = new Vector2(114, 114);
            controls.ShutterInnerDisk = hudLite
                ? Fill(diskGo, Ink, raycast: false)
                : FullImage(diskGo, sprites.GlassCircleBg, Ink, raycast: false);

            // State icon inside disk (Pause / Play / Lock)
            var iconGo = Node(diskGo, "State Icon");
            iconGo.anchorMin = iconGo.anchorMax = new Vector2(0.5f, 0.5f);
            iconGo.sizeDelta = new Vector2(46, 46);
            controls.ShutterStateIcon = hudLite
                ? Fill(iconGo, OnAccent, raycast: false)
                : FullImage(iconGo, sprites.IconPause, OnAccent, raycast: false);
            controls.ShutterStateIcon.gameObject.SetActive(false);

            // Right Column: Glass Points Toggle
            var rightCol = Column(actions, "Points Column", 10, new RectOffset(0, 0, 0, 0));
            var rightVlg = rightCol.GetComponent<VerticalLayoutGroup>();
            rightVlg.childAlignment = TextAnchor.MiddleCenter;
            rightVlg.childForceExpandWidth = false;
            rightCol.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1;
            controls.PointsButton = CreateGlassCircleButton(rightCol, "Points", sprites?.IconPoints, 96, 42,
                GlassSurface, Ink, GlassRim, onTogglePoints);
            controls.PointsBg = (Image)controls.PointsButton.targetGraphic;
            var pointsIconTf = controls.PointsButton.transform.Find("Icon");
            controls.PointsIcon = pointsIconTf != null ? pointsIconTf.GetComponent<Image>() : null;
            controls.PointsLabel = Caption(rightCol, "Points", 21, InkSecondary, true);
            controls.PointsLabel.alignment = TextAnchor.MiddleCenter;
            if (!hudLite) AddLegibilityShadow(controls.PointsLabel);

            // Panah arah di tepi kiri/kanan area aman setinggi tengah, tidak menerima sentuhan
            var arrowRect = Node(screen, "Direction Arrow");
            arrowRect.anchorMin = arrowRect.anchorMax = new Vector2(1f, 0.5f);
            arrowRect.pivot = new Vector2(0.5f, 0.5f);
            arrowRect.sizeDelta = new Vector2(64f, 64f);
            arrowRect.anchoredPosition = new Vector2(-52f, 0f);
            if (hudLite)
            {
                Fill(arrowRect, Panel, raycast: false);
                var arrowTxt = Caption(arrowRect, ">", 30, Ink, true);
                Stretch(arrowTxt.rectTransform);
                arrowTxt.alignment = TextAnchor.MiddleCenter;
                controls.DirectionArrowText = arrowTxt;
            }
            else
            {
                FullImage(arrowRect, sprites.GlassCircleBg, GlassElevated, raycast: false);
                var arrowRim = Node(arrowRect, "Rim");
                Stretch(arrowRim);
                FullImage(arrowRim, sprites.GlassCircleRim, GlassRim, raycast: false);
                var arrowIcon = Node(arrowRect, "Icon");
                arrowIcon.anchorMin = arrowIcon.anchorMax = new Vector2(0.5f, 0.5f);
                arrowIcon.sizeDelta = new Vector2(30f, 30f);
                FullImage(arrowIcon, sprites.IconPlay, Ink, raycast: false);
                controls.DirectionArrowIconRect = arrowIcon;
            }
            controls.DirectionArrowRect = arrowRect;
            controls.DirectionArrowRoot = arrowRect.gameObject;
            controls.DirectionArrowRoot.SetActive(false);

            return controls;
        }

        public static void SetButtonText(Button button, string label)
        {
            if (button != null) button.GetComponentInChildren<Text>().text = label;
        }

        public static void Show(Text element, string value)
        {
            if (element == null) return;
            element.text = value ?? "";
            element.gameObject.SetActive(!string.IsNullOrEmpty(value));
        }

        void Reset()
        {
            CloseModal();
            activeCamera?.CancelAllMotions();
            activeCamera = null;
            ClearChildren(backgroundLayer);
            if (screen != null)
            {
                screen.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(screen.gameObject);
            }
            screen = Node(safe, "Screen");
            Stretch(screen);
        }

        static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                UnityEngine.Object.Destroy(child);
            }
        }

        public void Dispose()
        {
            CloseModal();
            activeCamera?.CancelAllMotions();
            activeCamera = null;
            sprites?.Dispose();
            if (root != null) UnityEngine.Object.Destroy(root.gameObject);
        }

        Button CreateGlassPillButton(Transform parent, string label, Color bg, Color fg, Color rim, int height,
            Action action, int minWidth = 0, int fontSize = 26, bool accentGlass = false)
        {
            var rect = Node(parent, label);
            var le = rect.gameObject.AddComponent<LayoutElement>();
            le.minHeight = height;
            le.preferredHeight = height;
            if (minWidth > 0)
            {
                le.minWidth = minWidth;
                le.preferredWidth = minWidth;
            }
            var image = hudLite
                ? Fill(rect, accentGlass ? Accent : Panel, raycast: true)
                : SlicedPill(rect, accentGlass ? sprites.GlassAccentPillBg : sprites.GlassPillBg, bg, height, raycast: true);
            if (!hudLite && rim.a > 0f) AddPillRimOverlay(rect, sprites.GlassPillRim, rim, height);
            var btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = image;
            var colors = btn.colors;
            colors.disabledColor = new Color(0.75f, 0.75f, 0.75f, 0.45f);
            btn.colors = colors;
            if (action != null) btn.onClick.AddListener(() => action());
            var caption = Caption(rect, label, fontSize, fg, true);
            Stretch(caption.rectTransform, 14);
            caption.alignment = TextAnchor.MiddleCenter;
            return btn;
        }

        Button CreateGlassCircleButton(Transform parent, string name, Sprite iconSprite, int diameter, int iconSize,
            Color bg, Color iconColor, Color rim, Action action)
        {
            var rect = Node(parent, name);
            var le = rect.gameObject.AddComponent<LayoutElement>();
            le.minWidth = le.preferredWidth = diameter;
            le.minHeight = le.preferredHeight = diameter;
            var bgImg = hudLite
                ? Fill(rect, Panel, raycast: true)
                : FullImage(rect, sprites.GlassCircleBg, bg, raycast: true);
            if (!hudLite && rim.a > 0f)
            {
                var bGo = Node(rect, "Rim");
                Stretch(bGo);
                FullImage(bGo, sprites.GlassCircleRim, rim, raycast: false);
            }
            if (iconSprite != null)
            {
                var iconGo = Node(rect, "Icon");
                iconGo.anchorMin = iconGo.anchorMax = new Vector2(0.5f, 0.5f);
                iconGo.sizeDelta = new Vector2(iconSize, iconSize);
                FullImage(iconGo, iconSprite, iconColor, raycast: false);
            }
            else if (hudLite)
            {
                var caption = Caption(rect, name, 18, iconColor, true);
                Stretch(caption.rectTransform, 6);
                caption.alignment = TextAnchor.MiddleCenter;
            }
            var btn = rect.gameObject.AddComponent<Button>();
            btn.targetGraphic = bgImg;
            if (action != null) btn.onClick.AddListener(() => action());
            return btn;
        }

        Text Caption(Transform parent, string value, int size, Color color, bool bold)
        {
            var text = Node(parent, "Text").gameObject.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            text.text = value;
            text.color = color;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.supportRichText = false;
            return text;
        }

        static void AddLegibilityShadow(Graphic graphic)
        {
            var shadow = graphic.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.52f);
            shadow.effectDistance = new Vector2(0f, -1.5f);
        }

        static Image AddBorderOverlay(RectTransform parent, Sprite borderSprite, Color color)
        {
            var border = Node(parent, "Rim");
            border.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Stretch(border);
            return Sliced(border, borderSprite, color, raycast: false);
        }

        static Image SlicedPill(RectTransform rect, Sprite sprite, Color color, float targetHeight, bool raycast)
        {
            var image = Sliced(rect, sprite, color, raycast);
            if (sprite != null && targetHeight > 0f)
                image.pixelsPerUnitMultiplier = sprite.rect.height / targetHeight;
            return image;
        }

        static Image AddPillRimOverlay(RectTransform parent, Sprite borderSprite, Color color, float targetHeight)
        {
            var border = Node(parent, "Rim");
            border.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Stretch(border);
            return SlicedPill(border, borderSprite, color, targetHeight, raycast: false);
        }

        static RectTransform CenterWrap(Transform parent, string name)
        {
            var wrap = Row(parent, 0);
            wrap.name = name;
            return wrap;
        }

        static RectTransform Node(Transform parent, string name)
        {
            var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            return rect;
        }

        static void Stretch(RectTransform rect, int padding = 0)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(padding, padding);
            rect.offsetMax = new Vector2(-padding, -padding);
        }

        static Image Fill(RectTransform rect, Color color, bool raycast = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        static Image FullImage(RectTransform rect, Sprite sprite, Color color, bool raycast)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.preserveAspect = false;
            image.raycastTarget = raycast;
            return image;
        }

        static Image Sliced(RectTransform rect, Sprite sprite, Color color, bool raycast)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        static void AddHeight(RectTransform target, int height)
        {
            var size = target.gameObject.AddComponent<LayoutElement>();
            size.minHeight = height;
            size.flexibleWidth = 1;
        }

        static RectTransform Column(Transform parent, string name, float gap, RectOffset padding)
        {
            var rect = Node(parent, name);
            var layout = rect.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = gap;
            layout.padding = padding;
            layout.childForceExpandHeight = false;
            return rect;
        }

        static RectTransform Row(Transform parent, float gap)
        {
            var rect = Node(parent, "Row");
            var layout = rect.gameObject.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = gap;
            layout.childAlignment = TextAnchor.MiddleCenter;
            layout.childForceExpandHeight = false;
            layout.childForceExpandWidth = false;
            return rect;
        }

        sealed class ShutterPressTracker : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
        {
            public Action<bool> OnPressChanged;
            public void OnPointerDown(PointerEventData eventData) => OnPressChanged?.Invoke(true);
            public void OnPointerUp(PointerEventData eventData) => OnPressChanged?.Invoke(false);
            public void OnPointerExit(PointerEventData eventData) => OnPressChanged?.Invoke(false);
        }
    }
}
