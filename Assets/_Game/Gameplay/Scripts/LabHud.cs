using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 런타임 화면 UI (Screen Space Overlay, 씬/프리팹 수정 없음). 연구소 공포 액션 톤: 어두운 패널 + 1~3px 슬레이트 테두리 + 각진 픽셀 바.
    /// 플레이 중 시야를 가리지 않도록 가장자리에만 둔다:
    ///   좌하단  생존 정보  : HP 바(잔상 + 저체력 경고) / 손전등 배터리(5칸, ON·OFF·충전 중)
    ///   우하단  무기 정보  : 무기 아이콘·이름·탄창/예비 탄약·재장전 바 + 보유 무기 슬롯(숫자 키)
    ///   상단 중앙 보스 바   : 이름 · 페이즈 · 체력(50% 눈금) · 그림자 보호막 · 보스전 상태 한 줄
    ///   중앙 하단          : 토스트(체크포인트/획득/경고) · 조작 힌트 · 상호작용 프롬프트 [E]
    ///   화면 전체          : 피격 비네트(저체력 맥박) · 사망 화면 · 배너(보스 등장/처치) · 조준선(탄퍼짐/재장전)
    /// Debug Mode(IMGUI, 우상단/좌측 패널)는 이 UI 와 완전히 별개로 그려지며, 켜져 있을 때만 시스템 커서가 보인다.
    /// 정적 API 는 이전 버전과 같다 (Toast / Banner / ShowBoss / SetBoss / SetBossStatus / DamagePulse / ShowDeath) + Hint / SetPrompt / ClearPrompt.
    /// </summary>
    public class LabHud : MonoBehaviour
    {
        private static LabHud instance;

        // ── 팔레트 ──
        private static readonly Color PanelFill = new Color(0.035f, 0.045f, 0.06f, 0.84f);
        private static readonly Color PanelEdge = new Color(0.27f, 0.34f, 0.39f, 1f);
        private static readonly Color TextMain = new Color(0.88f, 0.93f, 0.95f, 1f);
        private static readonly Color TextDim = new Color(0.55f, 0.63f, 0.68f, 1f);
        private static readonly Color HpGood = new Color(0.36f, 0.88f, 0.62f, 1f);
        private static readonly Color HpMid = new Color(0.97f, 0.76f, 0.26f, 1f);
        private static readonly Color HpLow = new Color(0.92f, 0.22f, 0.2f, 1f);
        private static readonly Color BatCol = new Color(0.46f, 0.86f, 1f, 1f);
        private static readonly Color BossRed = new Color(0.78f, 0.1f, 0.14f, 1f);

        private TMP_FontAsset font;

        // 생존 정보
        private RectTransform survivalRoot;
        private Image hpFill, hpLag, hpIcon;
        private TextMeshProUGUI hpText;
        private float hpLagValue = 1f;
        private readonly List<Image> batCells = new List<Image>();
        private TextMeshProUGUI batText;
        private Image batIcon;

        // 무기 정보
        private RectTransform weaponRoot;
        private Image weaponIcon;
        private TextMeshProUGUI weaponName, weaponRole, ammoText;
        private Image reloadFill;
        private GameObject reloadRoot;
        private TextMeshProUGUI reloadLabel;
        private readonly List<WeaponSlotUi> slotUis = new List<WeaponSlotUi>();
        private float equipPop;

        private class WeaponSlotUi
        {
            public GameObject root;
            public Image edge, fill, icon;
            public TextMeshProUGUI key;
        }

        // 화면 전체
        private Image vignette;
        private CanvasGroup deathGroup;
        private Image deathBar;
        private TextMeshProUGUI deathSub;
        private float deathShownAt;
        private bool deathShown;
        private float damagePulse;

        // 토스트 / 힌트 / 프롬프트
        private CanvasGroup toastGroup;
        private RectTransform toastBox;
        private Image toastAccent;
        private TextMeshProUGUI toast;
        private float toastUntil;
        private float toastShownAt;
        private CanvasGroup hintGroup;
        private TextMeshProUGUI hint;
        private float hintUntil;
        private CanvasGroup promptGroup;
        private TextMeshProUGUI promptKey, promptText;
        private object promptOwner;
        private string promptWanted;

        // 보스
        private GameObject bossRoot;
        private TextMeshProUGUI bossName, bossPhase, bossStatus;
        private Image bossFill, bossLag, bossShield;
        private float bossLagValue = 1f;
        private float bossTarget = 1f;

        // 배너
        private CanvasGroup bannerGroup;
        private TextMeshProUGUI bannerTitle;
        private TextMeshProUGUI bannerSub;
        private float bannerUntil;

        // 조준선
        private RectTransform crosshair;
        private RectTransform[] ticks;
        private Image reloadRing;
        private RectTransform canvasRect;
        private bool cursorHidden;

        private static readonly Dictionary<string, Sprite> pixelCache = new Dictionary<string, Sprite>();

        public static LabHud Ensure()
        {
            if (instance == null)
            {
                GameObject go = new GameObject("LabHud");
                instance = go.AddComponent<LabHud>();
            }

            return instance;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            pixelCache.Clear();
        }

        private void Awake()
        {
            instance = this;
            font = TMP_Settings.defaultFontAsset;
            Build();
        }

        private void OnEnable()
        {
            LabWeaponSystem.Equipped += OnEquipped;
            LabWeaponSystem.Acquired += OnAcquired;
        }

        private void OnDisable()
        {
            LabWeaponSystem.Equipped -= OnEquipped;
            LabWeaponSystem.Acquired -= OnAcquired;
            RestoreCursor();
        }

        private void OnEquipped(LabWeaponSystem.Slot s)
        {
            equipPop = 1f;
        }

        private void OnAcquired(LabWeaponSystem.Slot s, bool isNew)
        {
            equipPop = 1f;
        }

        // ═══════════════ 구성 ═══════════════

        private void Build()
        {
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasRect = (RectTransform)transform;

            // 피격 비네트
            vignette = MakeImage("Vignette", transform, LabFxArt.Vignette, new Color(0.8f, 0f, 0f, 0f));
            Stretch(vignette.rectTransform);

            BuildSurvival();
            BuildWeapon();
            BuildBoss();
            BuildMessages();
            BuildDeath();
            BuildBanner();
            BuildCrosshair();
        }

        private void BuildSurvival()
        {
            survivalRoot = MakeRect("Survival", transform);
            Place(survivalRoot, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(34f, 30f), new Vector2(350f, 92f));

            RectTransform card = Box("Card", survivalRoot, PanelEdge, PanelFill);
            Stretch(card.parent as RectTransform);

            // HP
            hpIcon = MakeImage("HpIcon", card, PixelSprite("heart"), HpGood);
            Place(hpIcon.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -16f), new Vector2(28f, 24f));
            RectTransform hpBg = Box("HpBar", card, new Color(0.15f, 0.19f, 0.22f, 1f), new Color(0.02f, 0.02f, 0.03f, 1f));
            Place((RectTransform)hpBg.parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(52f, -14f), new Vector2(228f, 26f));
            hpLag = MakeImage("Lag", hpBg, LabFxArt.White, new Color(1f, 0.85f, 0.7f, 0.9f));
            Stretch(hpLag.rectTransform);
            hpLag.type = Image.Type.Filled;
            hpLag.fillMethod = Image.FillMethod.Horizontal;
            hpFill = MakeImage("Fill", hpBg, LabFxArt.White, HpGood);
            Stretch(hpFill.rectTransform);
            hpFill.type = Image.Type.Filled;
            hpFill.fillMethod = Image.FillMethod.Horizontal;
            for (int i = 1; i < 10; i++)
            {
                Image tick = MakeImage("Tick" + i, hpBg, LabFxArt.White, new Color(0f, 0f, 0f, 0.55f));
                Place(tick.rectTransform, new Vector2(i / 10f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(2f, 0f));
                tick.rectTransform.anchorMax = new Vector2(i / 10f, 1f);
                tick.rectTransform.sizeDelta = new Vector2(2f, 0f);
            }

            hpText = MakeText("HpText", card, "100", 28, TextMain, TextAlignmentOptions.Right);
            Place(hpText.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -12f), new Vector2(66f, 32f));

            // 배터리
            batIcon = MakeImage("BatIcon", card, PixelSprite("bolt"), BatCol);
            Place(batIcon.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(18f, 14f), new Vector2(20f, 26f));
            for (int i = 0; i < 5; i++)
            {
                RectTransform cell = Box("Cell" + i, card, new Color(0.16f, 0.2f, 0.24f, 1f), new Color(0.02f, 0.02f, 0.03f, 1f));
                Place((RectTransform)cell.parent, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(52f + i * 45f, 18f), new Vector2(40f, 16f));
                Image f = MakeImage("Fill", cell, LabFxArt.White, BatCol);
                Stretch(f.rectTransform);
                f.type = Image.Type.Filled;
                f.fillMethod = Image.FillMethod.Horizontal;
                batCells.Add(f);
            }

            batText = MakeText("BatText", card, "ON", 19, TextDim, TextAlignmentOptions.Right);
            Place(batText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-14f, 14f), new Vector2(56f, 26f));
        }

        private void BuildWeapon()
        {
            weaponRoot = MakeRect("Weapon", transform);
            Place(weaponRoot, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-34f, 30f), new Vector2(360f, 140f));

            // 슬롯 줄 (카드 위)
            for (int i = 0; i < 6; i++)
            {
                WeaponSlotUi s = new WeaponSlotUi();
                RectTransform fill = Box("Slot" + i, weaponRoot, PanelEdge, PanelFill);
                RectTransform outer = (RectTransform)fill.parent;
                Place(outer, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-i * 56f, 100f), new Vector2(50f, 36f));
                s.root = outer.gameObject;
                s.edge = outer.GetComponent<Image>();
                s.fill = fill.GetComponent<Image>();
                s.icon = MakeImage("Icon", fill, null, Color.white);
                Place(s.icon.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(2f, -2f), new Vector2(40f, 22f));
                s.icon.preserveAspect = true;
                s.key = MakeText("Key", fill, (i + 1).ToString(), 15, TextDim, TextAlignmentOptions.TopLeft);
                Place(s.key.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(3f, -1f), new Vector2(16f, 18f));
                slotUis.Add(s);
            }

            // 카드
            RectTransform card = Box("Card", weaponRoot, PanelEdge, PanelFill);
            RectTransform cardOuter = (RectTransform)card.parent;
            Place(cardOuter, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(360f, 92f));

            weaponIcon = MakeImage("Icon", card, null, Color.white);
            Place(weaponIcon.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(12f, 2f), new Vector2(132f, 64f));
            weaponIcon.preserveAspect = true;

            weaponName = MakeText("Name", card, "M9 PISTOL", 20, TextMain, TextAlignmentOptions.Right);
            Place(weaponName.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-14f, -8f), new Vector2(210f, 26f));
            ammoText = MakeText("Ammo", card, "12 / 12", 44, TextMain, TextAlignmentOptions.Right);
            ammoText.richText = true;
            Place(ammoText.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-14f, 6f), new Vector2(210f, 52f));
            weaponRole = MakeText("Role", card, "", 12, TextDim, TextAlignmentOptions.Left);
            Place(weaponRole.rectTransform, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(12f, 5f), new Vector2(150f, 16f));

            // 재장전 바 (카드 바로 위, 필요할 때만)
            reloadRoot = new GameObject("Reload", typeof(RectTransform));
            reloadRoot.transform.SetParent(weaponRoot, false);
            RectTransform rr = (RectTransform)reloadRoot.transform;
            Place(rr, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 98f), new Vector2(130f, 26f));
            RectTransform rb = Box("Bar", rr, PanelEdge, new Color(0.02f, 0.02f, 0.03f, 0.95f));
            Place((RectTransform)rb.parent, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(130f, 12f));
            reloadFill = MakeImage("Fill", rb, LabFxArt.White, new Color(1f, 0.85f, 0.4f, 1f));
            Stretch(reloadFill.rectTransform);
            reloadFill.type = Image.Type.Filled;
            reloadFill.fillMethod = Image.FillMethod.Horizontal;
            reloadLabel = MakeText("Label", rr, "RELOADING", 13, new Color(1f, 0.85f, 0.4f), TextAlignmentOptions.Left);
            Place(reloadLabel.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, 2f), new Vector2(130f, 16f));
            reloadRoot.SetActive(false);
        }

        private void BuildBoss()
        {
            bossRoot = new GameObject("BossBar", typeof(RectTransform));
            bossRoot.transform.SetParent(transform, false);
            RectTransform br = (RectTransform)bossRoot.transform;
            Place(br, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(920f, 96f));

            bossName = MakeText("Name", br, "", 26, new Color(0.96f, 0.86f, 0.86f), TextAlignmentOptions.Left);
            Place(bossName.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0f), new Vector2(700f, 32f));
            bossPhase = MakeText("Phase", br, "", 18, new Color(0.95f, 0.5f, 0.45f), TextAlignmentOptions.Right);
            Place(bossPhase.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -4f), new Vector2(200f, 26f));

            RectTransform hpBg = Box("Hp", br, new Color(0.36f, 0.27f, 0.28f, 1f), new Color(0.03f, 0.02f, 0.03f, 0.95f));
            Place((RectTransform)hpBg.parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -34f), new Vector2(920f, 26f));
            bossLag = MakeImage("Lag", hpBg, LabFxArt.White, new Color(1f, 0.85f, 0.6f, 0.9f));
            Stretch(bossLag.rectTransform);
            bossLag.type = Image.Type.Filled;
            bossLag.fillMethod = Image.FillMethod.Horizontal;
            bossFill = MakeImage("Fill", hpBg, LabFxArt.White, BossRed);
            Stretch(bossFill.rectTransform);
            bossFill.type = Image.Type.Filled;
            bossFill.fillMethod = Image.FillMethod.Horizontal;
            Image notch = MakeImage("PhaseNotch", hpBg, LabFxArt.White, new Color(1f, 1f, 1f, 0.85f));
            notch.rectTransform.anchorMin = new Vector2(0.5f, 0f);
            notch.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            notch.rectTransform.sizeDelta = new Vector2(3f, 0f);
            notch.rectTransform.anchoredPosition = Vector2.zero;

            RectTransform shBg = Box("Shield", br, new Color(0.25f, 0.2f, 0.38f, 1f), new Color(0.03f, 0.02f, 0.05f, 0.95f));
            Place((RectTransform)shBg.parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, -66f), new Vector2(920f, 12f));
            bossShield = MakeImage("Fill", shBg, LabFxArt.White, new Color(0.64f, 0.4f, 1f, 1f));
            Stretch(bossShield.rectTransform);
            bossShield.type = Image.Type.Filled;
            bossShield.fillMethod = Image.FillMethod.Horizontal;

            bossStatus = MakeText("Status", br, "", 18, new Color(1f, 0.95f, 0.8f), TextAlignmentOptions.Center);
            Place(bossStatus.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -82f), new Vector2(920f, 24f));
            bossRoot.SetActive(false);
        }

        private void BuildMessages()
        {
            // 토스트: 어두운 띠 + 왼쪽 색 막대
            RectTransform tRoot = MakeRect("Toast", transform);
            Place(tRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 250f), new Vector2(900f, 52f));
            toastGroup = tRoot.gameObject.AddComponent<CanvasGroup>();
            toastGroup.alpha = 0f;
            toastGroup.blocksRaycasts = false;
            toastBox = Box("Box", tRoot, new Color(0.2f, 0.25f, 0.29f, 1f), new Color(0.03f, 0.04f, 0.055f, 0.88f));
            RectTransform toastOuter = (RectTransform)toastBox.parent;
            Place(toastOuter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420f, 48f));
            toastAccent = MakeImage("Accent", toastBox, LabFxArt.White, Color.white);
            toastAccent.rectTransform.anchorMin = new Vector2(0f, 0f);
            toastAccent.rectTransform.anchorMax = new Vector2(0f, 1f);
            toastAccent.rectTransform.pivot = new Vector2(0f, 0.5f);
            toastAccent.rectTransform.sizeDelta = new Vector2(6f, 0f);
            toastAccent.rectTransform.anchoredPosition = Vector2.zero;
            toast = MakeText("Text", toastBox, "", 28, Color.white, TextAlignmentOptions.Center);
            Stretch(toast.rectTransform);
            toast.rectTransform.offsetMin = new Vector2(14f, 0f);
            toast.rectTransform.offsetMax = new Vector2(-8f, 0f);

            // 조작 힌트
            RectTransform hRoot = MakeRect("Hint", transform);
            Place(hRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 205f), new Vector2(1200f, 30f));
            hintGroup = hRoot.gameObject.AddComponent<CanvasGroup>();
            hintGroup.alpha = 0f;
            hintGroup.blocksRaycasts = false;
            hint = MakeText("Text", hRoot, "", 20, new Color(0.78f, 0.86f, 0.9f, 1f), TextAlignmentOptions.Center);
            Stretch(hint.rectTransform);

            // 상호작용 프롬프트
            RectTransform pRoot = MakeRect("Prompt", transform);
            Place(pRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(700f, 48f));
            promptGroup = pRoot.gameObject.AddComponent<CanvasGroup>();
            promptGroup.alpha = 0f;
            promptGroup.blocksRaycasts = false;
            RectTransform cap = Box("KeyCap", pRoot, new Color(0.85f, 0.9f, 0.93f, 1f), new Color(0.07f, 0.09f, 0.11f, 0.95f));
            RectTransform capOuter = (RectTransform)cap.parent;
            Place(capOuter, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-8f, 0f), new Vector2(44f, 44f));
            promptKey = MakeText("Key", cap, "E", 28, TextMain, TextAlignmentOptions.Center);
            Stretch(promptKey.rectTransform);
            promptText = MakeText("Text", pRoot, "", 26, TextMain, TextAlignmentOptions.Left);
            Place(promptText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0f, 0.5f), new Vector2(8f, 0f), new Vector2(560f, 40f));
        }

        private void BuildDeath()
        {
            GameObject death = new GameObject("Death", typeof(RectTransform));
            death.transform.SetParent(transform, false);
            Stretch((RectTransform)death.transform);
            deathGroup = death.AddComponent<CanvasGroup>();
            deathGroup.alpha = 0f;
            deathGroup.blocksRaycasts = false;
            Image dim = MakeImage("Dim", death.transform, LabFxArt.White, new Color(0.02f, 0f, 0f, 0.78f));
            Stretch(dim.rectTransform);
            Image red = MakeImage("RedEdge", death.transform, LabFxArt.Vignette, new Color(0.7f, 0f, 0f, 0.65f));
            Stretch(red.rectTransform);
            // 가로 띠
            Image band = MakeImage("Band", death.transform, LabFxArt.White, new Color(0f, 0f, 0f, 0.55f));
            Place(band.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(0f, 220f));
            band.rectTransform.anchorMax = new Vector2(1f, 0.5f);
            band.rectTransform.sizeDelta = new Vector2(0f, 220f);
            TextMeshProUGUI died = MakeText("YouDied", death.transform, "YOU DIED", 120, new Color(0.82f, 0.09f, 0.07f), TextAlignmentOptions.Center);
            died.characterSpacing = 18f;
            Place(died.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 26f), new Vector2(1400f, 150f));
            deathSub = MakeText("Sub", death.transform, "RESPAWNING", 28, new Color(0.82f, 0.78f, 0.78f), TextAlignmentOptions.Center);
            deathSub.characterSpacing = 6f;
            Place(deathSub.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -60f), new Vector2(1400f, 40f));
            RectTransform bar = Box("Progress", death.transform, new Color(0.4f, 0.12f, 0.12f, 1f), new Color(0.03f, 0f, 0f, 0.9f));
            Place((RectTransform)bar.parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -96f), new Vector2(360f, 10f));
            deathBar = MakeImage("Fill", bar, LabFxArt.White, new Color(0.85f, 0.15f, 0.12f, 1f));
            Stretch(deathBar.rectTransform);
            deathBar.type = Image.Type.Filled;
            deathBar.fillMethod = Image.FillMethod.Horizontal;
            deathBar.fillAmount = 0f;
        }

        private void BuildBanner()
        {
            GameObject banner = new GameObject("Banner", typeof(RectTransform));
            banner.transform.SetParent(transform, false);
            Stretch((RectTransform)banner.transform);
            bannerGroup = banner.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;
            Image band = MakeImage("Band", banner.transform, LabFxArt.White, new Color(0f, 0f, 0f, 0.6f));
            band.rectTransform.anchorMin = new Vector2(0f, 0.6f);
            band.rectTransform.anchorMax = new Vector2(1f, 0.78f);
            band.rectTransform.offsetMin = band.rectTransform.offsetMax = Vector2.zero;
            bannerTitle = MakeText("Title", banner.transform, "", 72, new Color(0.9f, 0.15f, 0.12f), TextAlignmentOptions.Center);
            bannerTitle.characterSpacing = 8f;
            bannerTitle.rectTransform.anchorMin = bannerTitle.rectTransform.anchorMax = new Vector2(0.5f, 0.71f);
            bannerSub = MakeText("Sub", banner.transform, "", 28, new Color(0.85f, 0.85f, 0.9f), TextAlignmentOptions.Center);
            bannerSub.characterSpacing = 4f;
            bannerSub.rectTransform.anchorMin = bannerSub.rectTransform.anchorMax = new Vector2(0.5f, 0.645f);
        }

        private void BuildCrosshair()
        {
            crosshair = MakeRect("Crosshair", transform);
            crosshair.sizeDelta = new Vector2(8f, 8f);
            Image dot = MakeImage("Dot", crosshair, LabFxArt.White, new Color(1f, 1f, 1f, 0.95f));
            dot.rectTransform.sizeDelta = new Vector2(4f, 4f);
            ticks = new RectTransform[4];
            for (int i = 0; i < 4; i++)
            {
                Image t = MakeImage("Tick" + i, crosshair, LabFxArt.White, new Color(1f, 1f, 1f, 0.9f));
                bool horizontal = i < 2;
                t.rectTransform.sizeDelta = horizontal ? new Vector2(10f, 3f) : new Vector2(3f, 10f);
                ticks[i] = t.rectTransform;
            }

            reloadRing = MakeImage("Reload", crosshair, LabFxArt.Ring, new Color(1f, 0.85f, 0.4f, 0.95f));
            reloadRing.rectTransform.sizeDelta = new Vector2(64f, 64f);
            reloadRing.type = Image.Type.Filled;
            reloadRing.fillMethod = Image.FillMethod.Radial360;
            reloadRing.fillOrigin = 2;
            reloadRing.enabled = false;
        }

        // ═══════════════ 갱신 ═══════════════

        private void Update()
        {
            UpdateSurvival();
            UpdateWeapon();
            UpdateOverlayEffects();
            UpdateMessages();
            UpdateBoss();
            UpdateCrosshair();
        }

        private void UpdateSurvival()
        {
            LabPlayerVitals v = LabCombat.Vitals;
            float hp = v != null ? v.HpRatio : 0f;
            hpLagValue = Mathf.MoveTowards(hpLagValue, hp, Time.deltaTime * (hpLagValue > hp ? 0.45f : 2f));
            hpFill.fillAmount = hp;
            hpLag.fillAmount = Mathf.Max(hp, hpLagValue);
            Color c = hp > 0.5f ? Color.Lerp(HpMid, HpGood, (hp - 0.5f) / 0.5f) : Color.Lerp(HpLow, HpMid, hp / 0.5f);
            if (hp < 0.3f && v != null && v.IsAlive)
            {
                float pulse = 0.65f + 0.35f * Mathf.Sin(Time.time * 8f);
                c = Color.Lerp(c, Color.white, (1f - pulse) * 0.35f);
            }

            hpFill.color = c;
            hpIcon.color = c;
            if (v != null)
            {
                hpText.text = Mathf.CeilToInt(v.Hp).ToString();
                hpText.color = hp < 0.3f ? HpLow : TextMain;
            }

            float charge = LabFlashlightPower.Charge;
            bool on = LabFlashlightPower.IsOn;
            bool locked = LabFlashlightPower.IsLockedOut;
            Color bc = locked ? HpLow : (charge < 0.2f ? (Mathf.Sin(Time.time * 14f) > 0f ? HpLow : HpMid) : (charge < 0.35f ? HpMid : BatCol));
            for (int i = 0; i < batCells.Count; i++)
            {
                float f = Mathf.Clamp01(charge * batCells.Count - i);
                batCells[i].fillAmount = f;
                batCells[i].color = bc;
            }

            batIcon.color = on ? bc : new Color(bc.r, bc.g, bc.b, 0.45f);
            batText.text = locked ? "WAIT" : (on ? "ON" : "OFF");
            batText.color = locked ? HpLow : (on ? bc : TextDim);
        }

        private void UpdateWeapon()
        {
            LabWeaponSystem ws = LabWeaponSystem.Instance;
            bool has = ws != null && ws.Current != null;
            weaponRoot.gameObject.SetActive(has);
            if (!has)
            {
                return;
            }

            LabWeaponSystem.Slot s = ws.Current;
            LabWeaponData d = s.data;
            equipPop = Mathf.MoveTowards(equipPop, 0f, Time.deltaTime * 5f);
            weaponRoot.localScale = Vector3.one * (1f + 0.05f * equipPop);

            if (weaponIcon.sprite != d.sprite)
            {
                weaponIcon.sprite = d.sprite;
            }

            weaponIcon.color = Color.white;
            weaponName.text = d.displayName;
            weaponName.color = Color.Lerp(TextMain, d.accent, 0.55f);
            weaponRole.text = ws.Reloading ? "" : d.role.Split('-')[0].Trim();

            bool dry = s.mag <= 0 && !ws.Reloading;
            bool low = s.mag <= Mathf.Max(1, d.magSize / 4);
            string mag = s.mag.ToString();
            string reserve = d.Infinite ? "∞" : s.reserve.ToString();
            Color ac = dry ? (Mathf.Sin(Time.time * 12f) > 0f ? HpLow : HpMid) : (low ? HpMid : TextMain);
            string hex = ColorUtility.ToHtmlStringRGB(ac);
            ammoText.text = "<color=#" + hex + ">" + mag + "</color><size=55%><color=#8FA0A8> / " + reserve + "</color></size>";

            reloadRoot.SetActive(ws.Reloading);
            if (ws.Reloading)
            {
                reloadFill.fillAmount = ws.ReloadProgress;
            }

            int n = Mathf.Min(slotUis.Count, ws.Count);
            for (int i = 0; i < slotUis.Count; i++)
            {
                WeaponSlotUi ui = slotUis[i];
                bool show = i < ws.Count && ws.Count > 1;
                ui.root.SetActive(show);
                if (!show)
                {
                    continue;
                }

                // 1 → N 이 왼쪽에서 오른쪽으로 읽히게 (오른쪽 끝 정렬)
                ((RectTransform)ui.root.transform).anchoredPosition = new Vector2(-(ws.Count - 1 - i) * 56f, 100f);

                LabWeaponSystem.Slot sl = ws.GetSlot(i);
                bool sel = i == ws.CurrentIndex;
                bool empty = !sl.data.Infinite && sl.mag <= 0 && sl.reserve <= 0;
                ui.edge.color = sel ? sl.data.accent : PanelEdge;
                ui.fill.color = sel ? new Color(0.09f, 0.1f, 0.13f, 0.95f) : PanelFill;
                ui.icon.sprite = sl.data.sprite;
                ui.icon.color = empty ? new Color(1f, 0.35f, 0.3f, 0.7f) : (sel ? Color.white : new Color(1f, 1f, 1f, 0.55f));
                ui.key.color = sel ? sl.data.accent : TextDim;
            }
        }

        private void UpdateOverlayEffects()
        {
            LabPlayerVitals v = LabCombat.Vitals;
            float low = 0f;
            if (v != null && v.IsAlive && v.HpRatio < 0.35f)
            {
                low = (0.35f - v.HpRatio) / 0.35f * (0.55f + 0.45f * Mathf.Sin(Time.time * 6f));
            }

            damagePulse = Mathf.MoveTowards(damagePulse, 0f, Time.deltaTime * 2.2f);
            Color c = vignette.color;
            c.a = Mathf.Clamp01(Mathf.Max(damagePulse, low * 0.55f)) * 0.9f;
            vignette.color = c;

            bannerGroup.alpha = Time.time < bannerUntil ? Mathf.MoveTowards(bannerGroup.alpha, 1f, Time.deltaTime * 3f) : Mathf.MoveTowards(bannerGroup.alpha, 0f, Time.deltaTime * 1.5f);

            if (deathShown)
            {
                deathBar.fillAmount = Mathf.Clamp01((Time.unscaledTime - deathShownAt) / 2.4f);
                deathSub.text = "RESPAWN  -  " + (string.IsNullOrEmpty(LabCheckpoint.CurrentLabel) ? "START" : LabCheckpoint.CurrentLabel);
            }
        }

        private void UpdateMessages()
        {
            bool toastOn = Time.time < toastUntil;
            toastGroup.alpha = toastOn ? Mathf.Min(1f, (Time.time - toastShownAt) / 0.12f) : Mathf.MoveTowards(toastGroup.alpha, 0f, Time.deltaTime * 2.5f);
            float slide = toastOn ? Mathf.Clamp01(1f - (Time.time - toastShownAt) / 0.18f) : 0f;
            ((RectTransform)toastBox.parent).anchoredPosition = new Vector2(0f, -10f * slide);

            hintGroup.alpha = Time.time < hintUntil ? Mathf.MoveTowards(hintGroup.alpha, 1f, Time.deltaTime * 4f) : Mathf.MoveTowards(hintGroup.alpha, 0f, Time.deltaTime * 2f);

            bool promptOn = promptOwner != null && !string.IsNullOrEmpty(promptWanted) && LabCombat.PlayerAlive;
            promptGroup.alpha = Mathf.MoveTowards(promptGroup.alpha, promptOn ? 1f : 0f, Time.deltaTime * 8f);
        }

        private void UpdateBoss()
        {
            if (!bossRoot.activeSelf)
            {
                return;
            }

            bossLagValue = Mathf.MoveTowards(bossLagValue, bossTarget, Time.deltaTime * (bossLagValue > bossTarget + 0.15f ? 0.6f : 0.25f));
            bossLag.fillAmount = Mathf.Max(bossLagValue, bossTarget);
            bossPhase.text = bossTarget <= 0.5f ? "PHASE II" : "PHASE I";
        }

        private void UpdateCrosshair()
        {
            LabPlayerVitals v = LabCombat.Vitals;
            bool alive = v != null && v.IsAlive;
            bool debug = Unleash.DebugTools.LabDebugMode.IsOn;
            bool show = alive && !debug && Application.isFocused;
            crosshair.gameObject.SetActive(show);
            if (show != cursorHidden)
            {
                cursorHidden = show;
                Cursor.visible = !show;
            }

            if (!show)
            {
                return;
            }

            Vector2 local;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRect, Input.mousePosition, null, out local);
            crosshair.anchorMin = crosshair.anchorMax = new Vector2(0.5f, 0.5f);
            crosshair.anchoredPosition = local;

            LabWeaponSystem ws = LabWeaponSystem.Instance;
            float gap = 9f;
            if (ws != null && ws.Current != null)
            {
                LabWeaponData d = ws.Current.data;
                gap += d.spread * 0.9f + ws.Bloom * 1.6f + Mathf.Clamp01(1f - ws.TimeSinceShot * 6f) * 5f;
                bool reloading = ws.Reloading;
                reloadRing.enabled = reloading;
                if (reloading)
                {
                    reloadRing.fillAmount = ws.ReloadProgress;
                }
            }

            gap = Mathf.Min(gap, 46f);
            ticks[0].anchoredPosition = new Vector2(-gap, 0f);
            ticks[1].anchoredPosition = new Vector2(gap, 0f);
            ticks[2].anchoredPosition = new Vector2(0f, gap);
            ticks[3].anchoredPosition = new Vector2(0f, -gap);
        }

        private void RestoreCursor()
        {
            if (cursorHidden)
            {
                cursorHidden = false;
                Cursor.visible = true;
            }
        }

        // ═══════════════ 정적 API ═══════════════

        public static void DamagePulse(float strength)
        {
            if (instance != null)
            {
                instance.damagePulse = Mathf.Max(instance.damagePulse, 0.3f + strength * 0.45f);
            }
        }

        public static void ShowDeath(bool show)
        {
            if (instance != null)
            {
                instance.StopAllCoroutines();
                instance.deathShown = show;
                if (show)
                {
                    instance.deathShownAt = Time.unscaledTime;
                    instance.deathBar.fillAmount = 0f;
                }

                instance.StartCoroutine(instance.FadeDeath(show ? 1f : 0f));
            }
        }

        private System.Collections.IEnumerator FadeDeath(float target)
        {
            while (!Mathf.Approximately(deathGroup.alpha, target))
            {
                deathGroup.alpha = Mathf.MoveTowards(deathGroup.alpha, target, Time.deltaTime * (target > 0f ? 1.5f : 3f));
                yield return null;
            }
        }

        public static void Toast(string text, Color color, float seconds = 2.2f)
        {
            if (instance == null)
            {
                return;
            }

            if (instance.toast.text == text && Time.time < instance.toastUntil)
            {
                instance.toastUntil = Time.time + seconds;
                return;
            }

            instance.toast.text = text;
            instance.toast.color = Color.Lerp(color, Color.white, 0.35f);
            instance.toastAccent.color = color;
            instance.toast.ForceMeshUpdate();
            float w = Mathf.Clamp(instance.toast.preferredWidth + 56f, 260f, 1500f);
            ((RectTransform)instance.toastBox.parent).sizeDelta = new Vector2(w, 48f);
            instance.toastShownAt = Time.time;
            instance.toastUntil = Time.time + seconds;
        }

        /// <summary>토스트 아래 한 줄 조작 안내 (무기 획득 시 등).</summary>
        public static void Hint(string text, float seconds)
        {
            if (instance == null)
            {
                return;
            }

            instance.hint.text = text;
            instance.hintUntil = Time.time + seconds;
        }

        /// <summary>화면 하단 중앙 상호작용 프롬프트. owner 는 해제할 때 같은 값을 넘긴다.</summary>
        public static void SetPrompt(object owner, string text, string key = "E")
        {
            if (instance == null)
            {
                return;
            }

            instance.promptOwner = owner;
            instance.promptWanted = text;
            instance.promptKey.text = key;
            instance.promptText.text = text;
        }

        public static void ClearPrompt(object owner)
        {
            if (instance != null && instance.promptOwner == owner)
            {
                instance.promptOwner = null;
                instance.promptWanted = null;
            }
        }

        public static void Banner(string title, string sub, Color titleColor, float seconds)
        {
            if (instance == null)
            {
                return;
            }

            instance.bannerTitle.text = title;
            instance.bannerTitle.color = titleColor;
            instance.bannerSub.text = sub;
            instance.bannerUntil = Time.time + seconds;
        }

        public static void ShowBoss(string name)
        {
            if (instance == null)
            {
                return;
            }

            instance.bossName.text = name;
            instance.bossTarget = 1f;
            instance.bossLagValue = 1f;
            instance.bossFill.fillAmount = 1f;
            instance.bossShield.fillAmount = 1f;
            instance.bossRoot.SetActive(true);
        }

        public static void HideBoss()
        {
            if (instance != null)
            {
                instance.bossRoot.SetActive(false);
            }
        }

        public static void SetBoss(float hpRatio, float shieldRatio, bool invulnerable)
        {
            if (instance == null)
            {
                return;
            }

            instance.bossTarget = Mathf.Clamp01(hpRatio);
            instance.bossFill.fillAmount = instance.bossTarget;
            instance.bossFill.color = invulnerable ? new Color(0.55f, 0.55f, 0.6f, 1f) : BossRed;
            instance.bossShield.fillAmount = Mathf.Clamp01(shieldRatio);
        }

        /// <summary>보스 체력바 아래 한 줄 상태 (예: "SEARCHLIGHTS 2/3", "EXPOSED!").</summary>
        public static void SetBossStatus(string text, Color color)
        {
            if (instance == null || instance.bossStatus == null)
            {
                return;
            }

            if (instance.bossStatus.text != text)
            {
                instance.bossStatus.text = text;
            }

            instance.bossStatus.color = color;
        }

        // ═══════════════ 생성 헬퍼 ═══════════════

        private static RectTransform MakeRect(string name, Transform parent)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            return (RectTransform)go.transform;
        }

        /// <summary>테두리(바깥 Image) + 안쪽 채움(Image). 안쪽 RectTransform 을 돌려주고, 바깥은 parent 로 얻는다.</summary>
        private RectTransform Box(string name, Transform parent, Color edge, Color fill, float border = 3f)
        {
            Image outer = MakeImage(name, parent, LabFxArt.White, edge);
            Stretch(outer.rectTransform);
            Image inner = MakeImage("Fill", outer.transform, LabFxArt.White, fill);
            inner.rectTransform.anchorMin = Vector2.zero;
            inner.rectTransform.anchorMax = Vector2.one;
            inner.rectTransform.offsetMin = new Vector2(border, border);
            inner.rectTransform.offsetMax = new Vector2(-border, -border);
            return inner.rectTransform;
        }

        private Image MakeImage(string name, Transform parent, Sprite sprite, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image img = go.AddComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private TextMeshProUGUI MakeText(string name, Transform parent, string text, float size, Color color, TextAlignmentOptions align)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            TextMeshProUGUI t = go.AddComponent<TextMeshProUGUI>();
            if (font != null)
            {
                t.font = font;
            }

            t.text = text;
            t.fontSize = size;
            t.fontStyle = FontStyles.Bold;
            t.alignment = align;
            t.color = color;
            t.enableWordWrapping = false;
            t.overflowMode = TextOverflowModes.Overflow;
            t.raycastTarget = false;
            t.rectTransform.sizeDelta = new Vector2(1600f, size * 1.6f);
            return t;
        }

        private static void Place(RectTransform rt, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.pivot = pivot;
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        // ── 런타임 픽셀 아이콘 (흰색, 틴트로 색을 입힌다) ──
        private static Sprite PixelSprite(string key)
        {
            Sprite s;
            if (pixelCache.TryGetValue(key, out s) && s != null)
            {
                return s;
            }

            string[] rows;
            switch (key)
            {
                case "heart":
                    rows = new[] { ".XX.XX.", "XXXXXXX", "XXXXXXX", ".XXXXX.", "..XXX..", "...X..." };
                    break;
                default: // bolt
                    rows = new[] { "...XX.", "..XX..", ".XXX..", "XXXXXX", "..XXX.", "..XX..", ".XX..." };
                    break;
            }

            int h = rows.Length, w = rows[0].Length;
            Texture2D t = new Texture2D(w, h, TextureFormat.RGBA32, false);
            t.filterMode = FilterMode.Point;
            t.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    t.SetPixel(x, h - 1 - y, rows[y][x] == 'X' ? Color.white : Color.clear);
                }
            }

            t.Apply(false, true);
            s = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 16f);
            s.name = "LabHud_" + key;
            pixelCache[key] = s;
            return s;
        }
    }
}
