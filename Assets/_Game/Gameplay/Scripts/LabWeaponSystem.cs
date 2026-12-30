using System;
using System.Collections.Generic;
using UnityEngine;

namespace Unleash.Gameplay
{
    /// <summary>
    /// 플레이어 무기 시스템 (획득 / 장착 / 교체 / 탄약 / 재장전 / 발사).
    /// 팀 원본 GunController 는 수정하지 않고 런타임에 enabled=false 로 꺼 둔 뒤, 같은 방식(총구 → 총알 프리팹 → 총구 화염)으로 대신 쏜다.
    ///   - 총알 피해/속도/수명은 무기별 총알 프리팹 Variant 의 Bullet 값 (Bullet.GetDamage 경로 그대로 → 적/보스 피격 코드 무수정)
    ///   - 마우스 왼쪽 발사 / R 재장전 / 마우스 휠·Q·1~4 교체 (Debug Mode 가 켜져 있으면 숫자 키는 텔레포트가 쓰므로 무시)
    ///   - 권총만 예비 탄약 무한 → 탄약이 떨어져도 진행이 막히지 않는다
    /// LabGameBootstrap 이 Player 에 붙인다 (Player.prefab 무수정).
    /// </summary>
    [DefaultExecutionOrder(90)]
    public class LabWeaponSystem : MonoBehaviour
    {
        public class Slot
        {
            public LabWeaponData data;
            public int mag;
            public int reserve;
        }

        private static LabWeaponSystem instance;

        private LabWeaponData[] library;
        private readonly List<Slot> slots = new List<Slot>();
        private int current;

        private GunController legacyGun;
        private Transform weaponPivot;
        private Transform weaponSprite;
        private SpriteRenderer weaponRenderer;
        private Transform muzzle;
        private LabPlayerVitals vitals;

        private float nextFire;
        private bool reloading;
        private float reloadStart;
        private float reloadEnd;
        private float bloom;
        private float lastShot = -9f;
        private float equipTime = -9f;
        private float lastClickDry = -9f;
        private float scroll;

        /// <summary>발사/교체/획득 때 HUD 가 반응하도록 (이벤트 대신 가벼운 정적 알림).</summary>
        public static event Action<LabWeaponData> Fired;
        public static event Action<Slot> Equipped;
        public static event Action<Slot, bool> Acquired;

        public static LabWeaponSystem Instance { get { return instance; } }
        public static bool Exists { get { return instance != null; } }

        public Slot Current { get { return slots.Count > 0 ? slots[Mathf.Clamp(current, 0, slots.Count - 1)] : null; } }
        public int CurrentIndex { get { return current; } }
        public int Count { get { return slots.Count; } }
        public Slot GetSlot(int i) { return slots[i]; }
        public bool Reloading { get { return reloading; } }
        public float ReloadProgress { get { return reloading ? Mathf.Clamp01((Time.time - reloadStart) / Mathf.Max(0.01f, reloadEnd - reloadStart)) : 0f; } }
        public float Bloom { get { return bloom; } }
        public float TimeSinceEquip { get { return Time.time - equipTime; } }
        public float TimeSinceShot { get { return Time.time - lastShot; } }
        public LabWeaponData[] Library { get { return library; } }

        public static LabWeaponSystem Attach(GameObject player, LabWeaponData[] library)
        {
            if (library == null || library.Length == 0 || library[0] == null)
            {
                return null;
            }

            LabWeaponSystem ws = player.GetComponent<LabWeaponSystem>();
            if (ws == null)
            {
                ws = player.AddComponent<LabWeaponSystem>();
            }

            ws.Init(library);
            return ws;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            instance = null;
            Fired = null;
            Equipped = null;
            Acquired = null;
        }

        private void Init(LabWeaponData[] lib)
        {
            instance = this;
            library = lib;
            legacyGun = GetComponent<GunController>();
            if (legacyGun != null)
            {
                legacyGun.enabled = false; // 원본 발사 로직 대신 이 컴포넌트가 쏜다
            }

            vitals = GetComponent<LabPlayerVitals>();
            weaponPivot = transform.Find("WeaponPivot");
            if (weaponPivot != null)
            {
                weaponSprite = weaponPivot.Find("WeaponSprite");
                muzzle = weaponPivot.Find("MuzzlePoint");
                weaponRenderer = weaponSprite != null ? weaponSprite.GetComponent<SpriteRenderer>() : null;
            }

            slots.Clear();
            Give(lib[0], false); // 시작 무기 = 첫 번째 (권총)
            ApplyLook();
            if (vitals != null)
            {
                vitals.Respawned += OnRespawned;
            }
        }

        private void OnDestroy()
        {
            if (vitals != null)
            {
                vitals.Respawned -= OnRespawned;
            }

            if (instance == this)
            {
                instance = null;
            }
        }

        private void OnRespawned()
        {
            // 사망 후 탄약이 바닥나 막히지 않도록 최소 한 탄창은 채워 준다
            reloading = false;
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                s.mag = s.data.magSize;
                if (!s.data.Infinite)
                {
                    s.reserve = Mathf.Max(s.reserve, s.data.magSize);
                }
            }
        }

        // ═══════════════ 획득 ═══════════════

        public int IndexOf(string id)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].data.id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        public bool Has(string id)
        {
            return IndexOf(id) >= 0;
        }

        /// <summary>무기를 얻는다. 이미 있으면 예비 탄약만 받는다. 새로 얻은 무기는 바로 든다.</summary>
        public Slot Give(LabWeaponData data, bool equip = true)
        {
            int idx = IndexOf(data.id);
            bool isNew = idx < 0;
            Slot slot;
            if (isNew)
            {
                slot = new Slot { data = data, mag = data.magSize, reserve = data.Infinite ? 0 : Mathf.Min(data.reserveMax, data.startReserve) };
                // 라이브러리 순서대로 정렬해 숫자 키 번호가 항상 같게
                int order = Array.IndexOf(library, data);
                int at = 0;
                while (at < slots.Count && Array.IndexOf(library, slots[at].data) < order)
                {
                    at++;
                }

                slots.Insert(at, slot);
                if (at <= current && slots.Count > 1)
                {
                    current++;
                }
            }
            else
            {
                slot = slots[idx];
                if (!data.Infinite)
                {
                    slot.reserve = Mathf.Min(data.reserveMax, slot.reserve + data.pickupReserve);
                }
            }

            if (Acquired != null)
            {
                Acquired(slot, isNew);
            }

            if (equip && isNew)
            {
                Equip(slots.IndexOf(slot));
            }

            return slot;
        }

        /// <summary>탄약 상자: 가진 모든 한정 무기에 예비 탄약 (무기별 획득량의 fraction 배).</summary>
        public void AddAmmo(float fraction)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                Slot s = slots[i];
                if (!s.data.Infinite)
                {
                    s.reserve = Mathf.Min(s.data.reserveMax, s.reserve + Mathf.CeilToInt(s.data.pickupReserve * fraction));
                }
            }
        }

        /// <summary>Debug / 테스트용: 라이브러리의 모든 무기를 얻고 탄약을 가득 채운다.</summary>
        public void GiveAll()
        {
            for (int i = 0; i < library.Length; i++)
            {
                if (library[i] != null)
                {
                    Slot s = Give(library[i], false);
                    s.mag = s.data.magSize;
                    s.reserve = s.data.Infinite ? 0 : s.data.reserveMax;
                }
            }
        }

        // ═══════════════ 장착 ═══════════════

        public void Equip(int index)
        {
            if (slots.Count == 0)
            {
                return;
            }

            index = ((index % slots.Count) + slots.Count) % slots.Count;
            bool changed = index != current || equipTime < 0f;
            current = index;
            reloading = false;
            bloom = 0f;
            nextFire = Time.time + 0.18f;
            equipTime = Time.time;
            ApplyLook();
            if (changed)
            {
                LabSfx.Play("gun_swap", transform.position, 0.04f, 0.8f);
            }

            if (Equipped != null)
            {
                Equipped(Current);
            }
        }

        private void ApplyLook()
        {
            Slot s = Current;
            if (s == null || weaponSprite == null)
            {
                return;
            }

            LabWeaponData d = s.data;
            if (weaponRenderer != null && d.sprite != null)
            {
                weaponRenderer.sprite = d.sprite;
            }

            weaponSprite.localScale = new Vector3(d.spriteScale, d.spriteScale, 1f);
            if (muzzle != null && muzzle.parent == weaponSprite.parent)
            {
                // 총알 생성 위치 = muzzle.TransformPoint(0.05, 0.2) → 총구 끝에 오도록
                muzzle.localPosition = new Vector3(weaponSprite.localPosition.x + d.muzzleTipX * d.spriteScale - 0.05f, 0f, 0f);
            }
        }

        // ═══════════════ 입력 ═══════════════

        private void Update()
        {
            Slot s = Current;
            if (s == null)
            {
                return;
            }

            if (vitals != null && !vitals.IsAlive)
            {
                return;
            }

            HandleSwitch();
            s = Current;
            LabWeaponData d = s.data;

            if (reloading)
            {
                if (Time.time >= reloadEnd)
                {
                    FinishReload(s);
                }
            }

            bloom = Mathf.MoveTowards(bloom, 0f, Time.deltaTime * 24f);

            if (!reloading && Input.GetKeyDown(KeyCode.R) && s.mag < d.magSize && (d.Infinite || s.reserve > 0))
            {
                StartReload(s);
            }

            bool trigger = d.automatic ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0);
            if (trigger && !reloading && Time.time >= nextFire)
            {
                if (s.mag > 0)
                {
                    Fire(s);
                }
                else if (d.Infinite || s.reserve > 0)
                {
                    StartReload(s);
                }
                else if (Time.time - lastClickDry > 0.3f)
                {
                    lastClickDry = Time.time;
                    nextFire = Time.time + 0.25f;
                    LabSfx.Play("gun_dry", transform.position, 0.02f, 0.9f);
                    LabHud.Toast("NO AMMO  -  FIND A CRATE OR SWITCH WEAPON", new Color(1f, 0.55f, 0.3f), 1.4f);
                }
            }
        }

        private void HandleSwitch()
        {
            if (slots.Count < 2)
            {
                return;
            }

            if (Input.GetKeyDown(KeyCode.Q))
            {
                Equip(current + 1);
                return;
            }

            float w = Input.mouseScrollDelta.y;
            if (Mathf.Abs(w) > 0.1f)
            {
                scroll += w;
                if (Mathf.Abs(scroll) >= 1f)
                {
                    Equip(current + (scroll > 0f ? -1 : 1));
                    scroll = 0f;
                    return;
                }
            }
            else
            {
                scroll = 0f;
            }

            if (Unleash.DebugTools.LabDebugMode.IsOn)
            {
                return; // 숫자 키 1~9 는 Debug 텔레포트
            }

            for (int i = 0; i < slots.Count && i < 9; i++)
            {
                if (Input.GetKeyDown(KeyCode.Alpha1 + i))
                {
                    if (i != current)
                    {
                        Equip(i);
                    }

                    return;
                }
            }
        }

        // ═══════════════ 재장전 / 발사 ═══════════════

        private void StartReload(Slot s)
        {
            reloading = true;
            reloadStart = Time.time;
            reloadEnd = Time.time + s.data.reloadTime;
            LabSfx.Play(s.data.reloadSfx, transform.position, 0.03f, 0.9f);
        }

        private void FinishReload(Slot s)
        {
            reloading = false;
            int need = s.data.magSize - s.mag;
            int take = s.data.Infinite ? need : Mathf.Min(need, s.reserve);
            s.mag += take;
            if (!s.data.Infinite)
            {
                s.reserve -= take;
            }

            nextFire = Time.time + 0.1f;
        }

        private void Fire(Slot s)
        {
            LabWeaponData d = s.data;
            if (muzzle == null || d.bulletPrefab == null)
            {
                return;
            }

            if (!LabDebugFlags.InfiniteAmmo)
            {
                s.mag--;
            }

            lastShot = Time.time;
            nextFire = Time.time + d.fireInterval;

            Vector3 origin = muzzle.TransformPoint(0.05f, 0.2f, 0f);
            float baseAngle = muzzle.eulerAngles.z;
            float spread = d.spread + bloom;
            int n = Mathf.Max(1, d.pellets);
            for (int i = 0; i < n; i++)
            {
                float off;
                if (n > 1)
                {
                    off = Mathf.Lerp(-spread * 0.5f, spread * 0.5f, i / (float)(n - 1)) + UnityEngine.Random.Range(-spread * 0.09f, spread * 0.09f);
                }
                else
                {
                    off = UnityEngine.Random.Range(-spread * 0.5f, spread * 0.5f);
                }

                Instantiate(d.bulletPrefab, origin, Quaternion.Euler(0f, 0f, baseAngle + off));
            }

            if (d.muzzlePrefab != null)
            {
                Instantiate(d.muzzlePrefab, origin, Quaternion.FromToRotation(-Vector3.right, muzzle.up), muzzle);
            }

            bloom = Mathf.Min(10f, bloom + d.bloomPerShot);
            if (d.ejectShell)
            {
                LabFx.Burst(origin - muzzle.right * 0.2f, new Color(0.95f, 0.78f, 0.3f, 1f), 1, 2.4f, 0.07f, 0.35f, 6f);
            }

            LabSfx.Play(d.fireSfx, transform.position, 0.05f, 1f);
            LabCameraRig.Shake(d.shake, d.shakeTime);
            if (Fired != null)
            {
                Fired(d);
            }

            // 마지막 탄을 쐈으면 자동 재장전 (예비 탄이 있을 때)
            if (s.mag <= 0 && (d.Infinite || s.reserve > 0))
            {
                nextFire = Mathf.Max(nextFire, Time.time + 0.2f);
                StartReload(s);
            }
        }
    }
}
