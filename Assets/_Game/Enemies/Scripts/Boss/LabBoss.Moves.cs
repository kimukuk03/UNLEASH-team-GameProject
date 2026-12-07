using System;
using System.Collections;
using Unleash.Gameplay;
using UnityEngine;

namespace Unleash.Enemies
{
    /// <summary>
    /// 보스 추가 공격: Stab(1) / 얼굴 투사체(1·2) / 소환(1·2) / Leap Slam(2).
    /// 기존 공격(Slam·Sweep·Scream·Charge)과 전환은 LabBoss.cs, 등명기 관련은 LabBoss.Light.cs.
    /// </summary>
    public partial class LabBoss
    {
        [Header("추가 공격")]
        [SerializeField] private float stabDamage = 20f;
        [SerializeField] private float stabLength = 10.5f;
        [SerializeField] private float stabWidth = 1.4f;
        [SerializeField] private float orbDamage = 8f;
        [SerializeField] private float leapDamage = 24f;
        [SerializeField] private float leapRadius = 3f;

        /// <summary>소환 요청 (근접 수, 스피터 수) → 실제 소환한 수. LabBossArena 가 채운다 (일반 적 프리팹/AI 그대로 사용).</summary>
        public Func<int, int, int> SummonHandler;
        /// <summary>현재 살아 있는 소환 적 수 (동시 상한 판단용).</summary>
        public Func<int> AddsAlive;

        private string currentAttack = "";
        private bool selfDriven;      // 돌진: 코루틴이 velocity 를 직접 씀
        private bool airborne;        // 도약 중: 접촉 피해 없음, 코루틴이 위치를 직접 씀
        private float jumpHeight;
        private float leapCrouch;
        private Vector2? moveTarget;  // Smash/Swat 로 등명기까지 이동
        private float moveTargetSpeed;
        private bool forceCombo;
        private float nextSummon;
        private float armStretchSpeed = 6f;

        private int SummonCap { get { return phase == 1 ? minionCapP1 : minionCapP2; } }

        private void ClearMoveFlags()
        {
            selfDriven = false;
            airborne = false;
            jumpHeight = 0f;
            leapCrouch = 0f;
            moveTarget = null;
            spreadArms = 0f;
            exposeLocked = false;
            legPlant = 0f;
            faceDim = 0f;
            armStretchSpeed = 6f;
            if (rb != null && state != BossState.Dead)
            {
                rb.isKinematic = false;
            }
        }

        // ── 거대 팔 찌르기 (Stab, 1 페이즈) : 긴 직선 예고 + 팔을 몸 뒤로 당김 → 매우 빠른 직선 찌르기. 옆으로 피해야 한다 ──
        private IEnumerator Stab()
        {
            moving = false;
            FacePlayer();
            lockFacing = true;
            float windup = phase == 1 ? 0.8f : 0.6f;
            yield return null; // 방향 전환이 리그에 반영되도록 한 프레임
            Vector2 shoulder = bigArm.position;
            Vector2 dir = (LabCombat.PlayerPos - shoulder).normalized;
            if (dir.sqrMagnitude < 0.01f)
            {
                dir = Vector2.down;
            }

            LabTelegraph tele = LabTelegraph.Line(shoulder, dir, stabLength, stabWidth, windup, LabTelegraph.Danger);
            CamHint(shoulder + dir * stabLength, 0.3f);
            // 팔을 반대쪽으로 끌어당김
            armAngleSpeed = 260f;
            armAngleTarget = Mathf.Atan2(-dir.x * facing, dir.y) * Mathf.Rad2Deg;
            armStretchTarget = 0.7f;
            LabSfx.Play("boss_windup", transform.position, 0.1f, 1.1f);
            float t = 0f;
            while (t < windup)
            {
                t += Time.deltaTime;
                shake = 0.03f * (t / windup);
                yield return null;
            }

            shake = 0f;
            // 찌르기
            armAngleSpeed = 5000f;
            armAngleTarget = Mathf.Atan2(dir.x * facing, -dir.y) * Mathf.Rad2Deg;
            armStretchSpeed = 45f;
            armStretchTarget = Mathf.Clamp(stabLength / armLength, 1f, 2.4f);
            tele.Trigger();
            LabSfx.Play("boss_lunge", shoulder, 0.05f, 1.2f);
            yield return Hold(0.06f);
            Vector2 tip = shoulder + dir * stabLength;
            LabCameraRig.Shake(0.3f, 0.25f);
            LabFx.Burst(tip, new Color(0.45f, 0.4f, 0.4f, 1f), 8, 5f, 0.25f, 0.4f);
            LabFx.Splat(tip, new Color(0.12f, 0.1f, 0.1f, 0.6f), 1.6f, 8f);
            if (DistanceToSegment(LabCombat.PlayerPos, shoulder, tip) <= stabWidth * 0.5f + 0.35f)
            {
                LabCombat.DamagePlayer(stabDamage, shoulder, 10f, "Boss Stab");
            }

            for (int i = 0; i < LabSearchlight.All.Count; i++)
            {
                LabSearchlight s = LabSearchlight.All[i];
                if (DistanceToSegment(s.transform.position, shoulder, tip) <= stabWidth * 0.5f + 0.6f && !s.IsRebooting)
                {
                    s.KnockOff(shoulder, 50f);
                }
            }

            yield return Hold(0.45f); // 팔이 뻗은 채 잠깐
            armStretchSpeed = 6f;
            armAngleSpeed = 300f;
            armAngleTarget = -20f;
            armStretchTarget = 1f;
            lockFacing = false;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float k = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * k);
        }

        // ── 몸통 얼굴 투사체 ──
        //   1페이즈: 얼굴들이 빛나며(0.85초, 분홍 부채꼴 예고) 플레이어 쪽으로 5발 부채꼴 (Rage 면 +1)
        //   2페이즈: 방사형 폭발(12발) + 조준 3발, 또는 큰 점액 3덩이(이동 경로 차단) + 조준 4발
        private IEnumerator FaceProjectiles()
        {
            moving = false;
            FacePlayer();
            int extra = Rage > 0.35f ? 1 : 0;
            Color tell = new Color(1f, 0.35f, 0.45f, 1f);
            Vector2 from = faceMuzzle != null ? (Vector2)faceMuzzle.position : Center + Vector2.up;
            Vector2 dir = (LabCombat.PlayerPos - from).normalized;
            if (phase == 1)
            {
                const float spread = 56f;
                float windup = 0.85f;
                LabTelegraph.Cone(from, dir, 8f, spread, windup, tell);
                yield return ChargeFaces(windup);
                from = faceMuzzle != null ? (Vector2)faceMuzzle.position : Center + Vector2.up;
                int count = 5 + extra;
                for (int i = 0; i < count; i++)
                {
                    float a = -spread * 0.5f + spread * i / (count - 1);
                    LabBossOrb.Launch(from + UnityEngine.Random.insideUnitCircle * 0.3f, Rotate(dir, a), 7.5f, orbDamage);
                }

                LabSfx.Play("spit", from, 0.1f, 1.3f);
                LabCameraRig.Shake(0.08f, 0.1f);
            }
            else if (UnityEngine.Random.value < 0.55f)
            {
                // 방사형
                float windup = 0.65f;
                LabTelegraph t = LabTelegraph.Circle(Center, 3.2f, windup, tell);
                CamHint(null, 0.5f); // 방사형 탄이 퍼지는 범위
                t.Follow(transform);
                yield return ChargeFaces(windup);
                Vector2 c = Center;
                int n = 12 + extra * 2;
                float start = UnityEngine.Random.value * 360f;
                for (int i = 0; i < n; i++)
                {
                    float a = start + 360f * i / n;
                    LabBossOrb.Launch(c, new Vector2(Mathf.Cos(a * Mathf.Deg2Rad), Mathf.Sin(a * Mathf.Deg2Rad)), 6f, orbDamage);
                }

                LabSfx.Play("spit", c, 0.1f, 1.4f);
                LabCameraRig.Shake(0.12f, 0.15f);
                yield return Hold(0.35f);
                from = faceMuzzle != null ? (Vector2)faceMuzzle.position : Center + Vector2.up;
                dir = (LabCombat.PlayerPos - from).normalized;
                for (int i = 0; i < 3; i++)
                {
                    LabBossOrb.Launch(from, Rotate(dir, (i - 1) * 12f), 9f, orbDamage);
                }

                LabSfx.Play("spit", from, 0.1f, 1.2f);
            }
            else
            {
                // 큰 점액 지대: 플레이어 위치 + 이동 방향 앞 + 옆 → 움직일 길을 좁힌다
                float windup = 0.6f;
                yield return ChargeFaces(windup);
                Vector2 p = LabCombat.PlayerPos;
                Vector2 v = LabCombat.PlayerVelocity;
                Vector2 ahead = v.sqrMagnitude > 0.5f ? v.normalized : (p - (Vector2)transform.position).normalized;
                Vector2 side = new Vector2(-ahead.y, ahead.x);
                Vector2[] spots = { p, p + ahead * 3f, p + side * 3f * (UnityEngine.Random.value < 0.5f ? 1f : -1f) };
                for (int i = 0; i < spots.Length; i++)
                {
                    LabAcidSettings s = spitAcid;
                    s.flightTime = spitAcid.flightTime + i * 0.1f;
                    s.poolRadius = 1.8f;
                    s.poolDuration = 6f;
                    Vector2 m = faceMuzzle != null ? (Vector2)faceMuzzle.position : Center + Vector2.up;
                    LabAcidProjectile.Launch(m, ClampArena(spots[i]), s);
                    LabSfx.Play("spit", m, 0.15f);
                    yield return Hold(0.1f);
                }

                from = faceMuzzle != null ? (Vector2)faceMuzzle.position : Center + Vector2.up;
                dir = (LabCombat.PlayerPos - from).normalized;
                for (int i = 0; i < 4 + extra; i++)
                {
                    LabBossOrb.Launch(from, Rotate(dir, (i - 1.5f) * 14f), 8f, orbDamage);
                }
            }

            faceCharge = 0f;
            yield return Hold(0.35f);
        }

        private IEnumerator ChargeFaces(float windup)
        {
            LabSfx.Play("spitter_charge", transform.position, 0.05f, 1.2f);
            float t = 0f;
            while (t < windup)
            {
                t += Time.deltaTime;
                faceCharge = t / windup;
                if (UnityEngine.Random.value < Time.deltaTime * 14f)
                {
                    Vector2 f = faceMuzzle != null ? (Vector2)faceMuzzle.position : Center + Vector2.up;
                    LabFx.Spawn(LabFxArt.SoftDisc, f + UnityEngine.Random.insideUnitCircle * 0.8f, new Color(1f, 0.4f, 0.5f, 0.7f), 0.5f, 0.2f);
                }

                yield return null;
            }
        }

        private static Vector2 Rotate(Vector2 v, float deg)
        {
            float r = deg * Mathf.Deg2Rad;
            float c = Mathf.Cos(r), s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        // ── 소환 : 배 입이 열리며 울부짖음 → 환풍구에서 1페이즈 허스크 2~3 / 2페이즈 허스크 2 + 스피터 1 (동시 상한 3/4) ──
        private bool CanSummon()
        {
            if (SummonHandler == null || !summonEnabled || Time.time < nextSummon)
            {
                return false;
            }

            return AddsAlive == null || AddsAlive() < SummonCap;
        }

        private IEnumerator Summon()
        {
            moving = false;
            nextSummon = Time.time + summonCooldown;
            if (SummonHandler == null || !summonEnabled)
            {
                yield return Walk(1.2f);
                yield break;
            }

            LabSfx.Play("boss_roar", transform.position, 0.1f, 0.7f);
            float t = 0f;
            while (t < 0.8f)
            {
                t += Time.deltaTime;
                bellyOpen = Mathf.Clamp01(t / 0.5f) * 0.7f;
                shake = 0.03f;
                yield return null;
            }

            int alive = AddsAlive != null ? AddsAlive() : 0;
            int room = Mathf.Max(0, SummonCap - alive);
            int husks = phase == 1 ? Mathf.Min(UnityEngine.Random.Range(2, 4), room) : Mathf.Min(2, room);
            int spitters = phase == 2 ? Mathf.Min(1, room - husks) : 0;
            if (husks + spitters > 0)
            {
                SummonHandler(husks, spitters);
                LabCameraRig.Shake(0.15f, 0.3f);
            }

            yield return Hold(0.4f);
            shake = 0f;
            float close = 0f;
            while (close < 0.3f)
            {
                close += Time.deltaTime;
                bellyOpen = 0.7f * (1f - close / 0.3f);
                yield return null;
            }

            bellyOpen = 0f;
        }

        // ── 도약 내려찍기 (Leap Slam, 2 페이즈) : 큰 원 예고 → 다리 수축(웅크림) → 따라오다 고정 → 도약 → 착지 충격파 ──
        private IEnumerator Leap()
        {
            moving = false;
            FacePlayer();
            lockFacing = true;
            const float windup = 1.1f;
            Vector2 target = ClampArena(LabCombat.PlayerPos);
            LabTelegraph inner = LabTelegraph.Circle(target, leapRadius, windup, LabTelegraph.Danger);
            LabTelegraph outer = LabTelegraph.Circle(target, leapRadius * 1.8f, windup, new Color(1f, 0.6f, 0.3f, 0.5f));
            CamHint(target, 0.9f); // 도약 → 착지점까지 한 화면에
            LabSfx.Play("boss_windup", transform.position, 0.1f, 0.9f);
            float t = 0f;
            while (t < windup)
            {
                t += Time.deltaTime;
                leapCrouch = Mathf.Clamp01(t / 0.7f);
                shake = 0.02f + 0.03f * leapCrouch;
                if (t < windup - 0.45f)
                {
                    target = ClampArena(Vector2.MoveTowards(target, LabCombat.PlayerPos, 5f * Time.deltaTime));
                    inner.MoveTo(target);
                    outer.MoveTo(target);
                    CamHint(target, 0.9f);
                }

                yield return null;
            }

            shake = 0f;
            // 도약
            airborne = true;
            rb.velocity = Vector2.zero;
            rb.isKinematic = true;
            Vector2 from = rb.position;
            LabSfx.Play("boss_lunge", from, 0.05f, 0.8f);
            LabFx.Burst(from, new Color(0.4f, 0.38f, 0.38f, 1f), 8, 4f, 0.3f, 0.4f);
            const float air = 0.5f;
            t = 0f;
            while (t < air)
            {
                t += Time.fixedDeltaTime;
                float k = Mathf.Clamp01(t / air);
                rb.MovePosition(Vector2.Lerp(from, target, Mathf.SmoothStep(0f, 1f, k)));
                jumpHeight = Mathf.Sin(k * Mathf.PI) * 3f;
                leapCrouch = Mathf.Max(0f, 1f - k * 4f);
                yield return new WaitForFixedUpdate();
            }

            // 착지
            jumpHeight = 0f;
            leapCrouch = 0.6f;
            rb.position = target;
            rb.isKinematic = false;
            airborne = false;
            inner.Trigger();
            outer.Trigger();
            LabSfx.Play("boss_slam", target, 0.05f, 1.1f);
            LabCameraRig.Shake(0.7f, 0.55f);
            LabHitStop.Trigger(0.08f);
            LabFx.Shockwave(target, new Color(1f, 0.85f, 0.7f, 0.9f), 0.5f, leapRadius * 1.3f, 0.35f);
            LabFx.Shockwave(target, new Color(1f, 0.6f, 0.35f, 0.6f), leapRadius, leapRadius * 2.2f, 0.55f);
            LabFx.Burst(target, new Color(0.45f, 0.4f, 0.4f, 1f), 16, 7f, 0.35f, 0.55f);
            LabFx.Splat(target, new Color(0.12f, 0.1f, 0.1f, 0.75f), leapRadius * 2f, 10f);
            float d = Vector2.Distance(LabCombat.PlayerPos, target);
            if (d <= leapRadius)
            {
                LabCombat.DamagePlayer(leapDamage, target, 12f, "Boss Leap");
            }
            else if (d <= leapRadius * 1.8f)
            {
                LabCombat.DamagePlayer(leapDamage * 0.4f, target, 9f, "Leap Shockwave");
            }

            KnockLightsNear(target, leapRadius * 1.8f, 45f);
            float rec = 0f;
            while (rec < 0.7f)
            {
                rec += Time.deltaTime;
                leapCrouch = 0.6f * (1f - rec / 0.7f);
                yield return null;
            }

            leapCrouch = 0f;
            lockFacing = false;
        }
    }
}
