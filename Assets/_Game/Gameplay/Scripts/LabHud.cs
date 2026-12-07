using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 런타임 화면 UI (Screen Space Overlay, 씬/프리팹 수정 없음).
    /// - 피격 붉은 비네트 + 저체력 맥박
    /// - "YOU DIED" 화면
    /// - 토스트 문구 (체크포인트, 아이템, 배터리)
    /// - 보스 체력바 (이름, HP, 그림자 보호막, 50% 페이즈 눈금)
    /// </summary>
    public class LabHud : MonoBehaviour
    {
        private static LabHud instance;

        private Image vignette;
        private CanvasGroup deathGroup;
        private TextMeshProUGUI toast;
        private float toastUntil;
        private float damagePulse;

        private GameObject bossRoot;
        private TextMeshProUGUI bossName;
        private Image bossFill;
        private Image bossLag;
        private Image bossShield;
        private TextMeshProUGUI bossStatus;
        private float bossLagValue = 1f;
        private float bossTarget = 1f;

        private CanvasGroup bannerGroup;
        private TextMeshProUGUI bannerTitle;
        private TextMeshProUGUI bannerSub;
        private float bannerUntil;

        private TMP_FontAsset font;

        public static LabHud Ensure()
        {
            if (instance == null)
            {
                GameObject go = new GameObject("LabHud");
                instance = go.AddComponent<LabHud>();
            }

            return instance;
        }

        private void Awake()
        {
            instance = this;
            font = TMP_Settings.defaultFontAsset;
            Build();
        }

        private void Build()
        {
            Canvas canvas = gameObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;
            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 비네트
            vignette = MakeImage("Vignette", transform, LabFxArt.Vignette, new Color(0.8f, 0f, 0f, 0f));
            Stretch(vignette.rectTransform);
            vignette.raycastTarget = false;

            // 사망 화면
            GameObject death = new GameObject("Death", typeof(RectTransform));
            death.transform.SetParent(transform, false);
            Stretch((RectTransform)death.transform);
            deathGroup = death.AddComponent<CanvasGroup>();
            deathGroup.alpha = 0f;
            deathGroup.blocksRaycasts = false;
            Image dim = MakeImage("Dim", death.transform, LabFxArt.White, new Color(0.03f, 0f, 0f, 0.72f));
            Stretch(dim.rectTransform);
            TextMeshProUGUI died = MakeText("YouDied", death.transform, "YOU DIED", 110, new Color(0.85f, 0.1f, 0.08f));
            died.rectTransform.anchoredPosition = new Vector2(0f, 40f);
            TextMeshProUGUI sub = MakeText("Sub", death.transform, "RETURNING TO LAST SAFE ROOM...", 30, new Color(0.85f, 0.8f, 0.8f));
            sub.rectTransform.anchoredPosition = new Vector2(0f, -50f);

            // 토스트
            toast = MakeText("Toast", transform, "", 34, Color.white);
            toast.rectTransform.anchorMin = toast.rectTransform.anchorMax = new Vector2(0.5f, 0.22f);
            toast.alpha = 0f;

            // 보스 바
            bossRoot = new GameObject("BossBar", typeof(RectTransform));
            bossRoot.transform.SetParent(transform, false);
            RectTransform br = (RectTransform)bossRoot.transform;
            br.anchorMin = br.anchorMax = new Vector2(0.5f, 1f);
            br.pivot = new Vector2(0.5f, 1f);
            br.anchoredPosition = new Vector2(0f, -36f);
            br.sizeDelta = new Vector2(1000f, 70f);
            bossName = MakeText("Name", bossRoot.transform, "", 30, new Color(0.95f, 0.85f, 0.85f));
            bossName.rectTransform.anchorMin = bossName.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            bossName.rectTransform.anchoredPosition = new Vector2(0f, -14f);
            Image bg = MakeImage("Bg", bossRoot.transform, LabFxArt.White, new Color(0f, 0f, 0f, 0.75f));
            SetBar(bg.rectTransform, -38f, 26f, 1004f);
            bossLag = MakeImage("Lag", bossRoot.transform, LabFxArt.White, new Color(1f, 0.85f, 0.6f, 0.9f));
            SetBar(bossLag.rectTransform, -40f, 22f, 1000f);
            bossLag.type = Image.Type.Filled;
            bossLag.fillMethod = Image.FillMethod.Horizontal;
            bossFill = MakeImage("Fill", bossRoot.transform, LabFxArt.White, new Color(0.75f, 0.08f, 0.1f, 1f));
            SetBar(bossFill.rectTransform, -40f, 22f, 1000f);
            bossFill.type = Image.Type.Filled;
            bossFill.fillMethod = Image.FillMethod.Horizontal;
            bossShield = MakeImage("Shield", bossRoot.transform, LabFxArt.White, new Color(0.62f, 0.35f, 1f, 0.95f));
            SetBar(bossShield.rectTransform, -64f, 6f, 1000f);
            bossShield.type = Image.Type.Filled;
            bossShield.fillMethod = Image.FillMethod.Horizontal;
            bossStatus = MakeText("Status", bossRoot.transform, "", 20, new Color(1f, 0.95f, 0.8f));
            bossStatus.rectTransform.anchorMin = bossStatus.rectTransform.anchorMax = new Vector2(0.5f, 1f);
            bossStatus.rectTransform.anchoredPosition = new Vector2(0f, -76f);
            Image notch = MakeImage("PhaseNotch", bossRoot.transform, LabFxArt.White, new Color(1f, 1f, 1f, 0.8f));
            SetBar(notch.rectTransform, -38f, 26f, 3f);
            bossRoot.SetActive(false);

            // 배너 (보스 등장/처치)
            GameObject banner = new GameObject("Banner", typeof(RectTransform));
            banner.transform.SetParent(transform, false);
            Stretch((RectTransform)banner.transform);
            bannerGroup = banner.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;
            bannerTitle = MakeText("Title", banner.transform, "", 76, new Color(0.9f, 0.15f, 0.12f));
            bannerTitle.rectTransform.anchorMin = bannerTitle.rectTransform.anchorMax = new Vector2(0.5f, 0.68f);
            bannerSub = MakeText("Sub", banner.transform, "", 30, new Color(0.85f, 0.85f, 0.9f));
            bannerSub.rectTransform.anchorMin = bannerSub.rectTransform.anchorMax = new Vector2(0.5f, 0.6f);
        }

        private void Update()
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

            float t = Time.time < toastUntil ? 1f : Mathf.MoveTowards(toast.alpha, 0f, Time.deltaTime * 2f);
            toast.alpha = t;

            bannerGroup.alpha = Time.time < bannerUntil ? Mathf.MoveTowards(bannerGroup.alpha, 1f, Time.deltaTime * 3f) : Mathf.MoveTowards(bannerGroup.alpha, 0f, Time.deltaTime * 1.5f);

            if (bossRoot.activeSelf)
            {
                bossLagValue = Mathf.MoveTowards(bossLagValue, bossTarget, Time.deltaTime * (bossLagValue > bossTarget + 0.15f ? 0.6f : 0.25f));
                bossLag.fillAmount = Mathf.Max(bossLagValue, bossTarget);
            }
        }

        // ── 정적 API ──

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
            instance.toast.color = color;
            instance.toast.alpha = 1f;
            instance.toastUntil = Time.time + seconds;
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
            instance.bossFill.color = invulnerable ? new Color(0.55f, 0.55f, 0.6f, 1f) : new Color(0.75f, 0.08f, 0.1f, 1f);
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

        // ── 생성 헬퍼 ──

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

        private TextMeshProUGUI MakeText(string name, Transform parent, string text, float size, Color color)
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
            t.alignment = TextAlignmentOptions.Center;
            t.color = color;
            t.enableWordWrapping = false;
            t.raycastTarget = false;
            t.rectTransform.sizeDelta = new Vector2(1600f, size * 1.6f);
            return t;
        }

        private static void Stretch(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static void SetBar(RectTransform rt, float y, float h, float w)
        {
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}
