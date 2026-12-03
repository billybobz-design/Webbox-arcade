using System.Collections.Generic;
using UnityEngine;

namespace Webbox.Training
{
    public interface ITrainingHitTarget
    {
        Rect Hurtbox { get; }
        int Health { get; }
        int MaxHealth { get; }
        bool CanBeHit { get; }
        bool CanBeThrown { get; }
        bool ReceiveAttack(int damage, FighterSpritePack.AttackLevel level, int attackDirection,
            float hitStop = 0f, Vector2? contact = null, float knockbackMultiplier = 1f);
    }

    internal interface IWaistHoldTarget : ITrainingHitTarget
    {
        void BeginWaistHold(TrainingFighter holder, float shiftX);
        void ApplyWaistHoldDamage(int damage);
        void EndWaistHold();
    }

    [System.Serializable]
    internal struct TrainingImpact
    {
        public Vector2 position;
        public float intensity;
        public bool blocked;
        public bool heavy;

        internal static Vector2 ContactPoint(Rect hit, Rect hurt) => new(
            (Mathf.Max(hit.xMin, hurt.xMin) + Mathf.Min(hit.xMax, hurt.xMax)) * .5f,
            (Mathf.Max(hit.yMin, hurt.yMin) + Mathf.Min(hit.yMax, hurt.yMax)) * .5f);
    }

    public sealed class TrainingFighter : MonoBehaviour, IWaistHoldTarget
    {
        public enum PunchPhase { Ready, Windup, Active, Recovery, Holding, Crossing }
        public enum PunchKind
        {
            None, LowPunch, HighPunch, LowKick, HighKick, CrouchPunch, Uppercut,
            Sweep, Roundhouse, JumpPunch, JumpKick,
            // Keep the move IDs used by LAN pose snapshots.
            CrouchLowKick = 12, CrouchHighKick, Throw, WaistHold, RisingUppercut
        }

        public enum AttackButton { None, LP, HP, LK, HK, WaistHold, RisingUppercut }
        public enum Stance { Idle, Walk, Guard, Crouch, CrouchGuard, Jump, Land, Held, Knockout, Rise, Knockdown }

        private const float CrouchPoseSeconds = 0.09f;
        private const float PunchFatigueGrace = .50f;
        private const float PunchFatigueDecaySeconds = .22f;
        private const float MaxPunchFatigue = 5f;
        private const float ThrowRange = 0.86f;
        private const float ThrowReactionSeconds = .27f;
        private const float WaistHoldTickSeconds = .5f;
        private const float WaistHoldCrossSeconds = .28f;
        private const float WaistHoldSpacing = .48f;
        private const int WaistHoldEscapePresses = 3;
        private const float DamageMultiplier = .65f;
        private const float RisingUppercutKnockback = 2.5f;
        private const float KnockoutSeconds = .44f;
        internal const float RiseSeconds = .72f;
        internal const float BlockReactionSeconds = .09f;
        internal static readonly Color BlockFlash = new Color(.58f, .8f, 1f);

        [Header("Movement")]
        [SerializeField, Min(0f)] private float moveSpeed = 4.2f;
        [SerializeField, Min(0f)] private float bodyHalfWidth = 0.42f;
        [SerializeField, Min(0.1f)] private float jumpSeconds = 0.58f;
        [SerializeField, Min(0.1f)] private float jumpHeight = 1.25f;
        [SerializeField, Min(0.01f)] private float landingSeconds = 0.1f;
        [SerializeField] private bool faceLeftAtSpawn;

        [Header("Sprites")]
        [SerializeField] private SpriteRenderer artwork;
        [SerializeField] private FighterSpritePack spritePack;
        [SerializeField, Min(1f)] private float idleFramesPerSecond = 3f;
        [SerializeField, Min(1f)] private float walkFramesPerSecond = 12f;

        private Vector3 spawnPosition;
        private Sprite fallbackSprite;
        private SpriteRenderer airShadow;
        private SpriteRenderer nearArmArtwork;
        private SpriteMotionBlur motionBlur;
        private Dictionary<Sprite, Sprite> nearArmFrames;
        private Color baseColor;
        private Quaternion restRotation;
        private Vector3 restPosition;
        private Vector3? restScale;
        private int restSortingOrder;
        private const float HitFlashSeconds = 0.15f;
        private float hitFlashTime;
        private float reactionTime;
        private float recoilSpeed;
        private float recoilTime;
        private int hitDirection;
        private TrainingImpact impact;
        private bool thrown;
        private Color impactColor;
        private Vector3 throwStart;
        private int throwDirection;
        private FighterSpritePack.Move punch;
        private int facing = 1;
        private float punchTime;
        private float punchFatigue;
        private float punchFatigueDelay;
        private float poseTime;
        private float hitStopTime;
        private Vector3 fallStart;
        private bool landed;
        private IWaistHoldTarget holdTarget;
        private int waistHoldDirection;
        private float holdCrossStart;
        private float holdCrossEnd;
        private TrainingFighter heldBy;
        private int escapePresses;

        public PunchPhase Phase { get; private set; }
        public PunchKind CurrentPunch { get; private set; }
        public Stance CurrentStance { get; private set; }
        internal FighterSpritePack SpritePack => spritePack;
        public string LastResult { get; private set; }
        public bool HitPaused => hitStopTime > 0f;
        internal bool InHitStun => reactionTime > 0f && LastResult == "HURT" && !thrown;
        internal bool InBlockStun => reactionTime > 0f && LastResult == "BLOCK";
        internal TrainingImpact Impact => impact;
        internal float PunchFatigueRatio => punchFatigue / MaxPunchFatigue;
        public FighterSpritePack.AttackLevel CurrentLevel => punch.level;
        public int Facing => facing;
        public int MaxHealth => spritePack != null ? spritePack.MaxHealth : 100;
        public int Health { get; private set; }
        private float MoveSpeed => moveSpeed * (spritePack != null ? spritePack.MoveSpeedMultiplier : 1f);
        private bool IsCrouched => CurrentStance is Stance.Crouch or Stance.CrouchGuard;
        internal bool HasBodyCollision => Health > 0 && !thrown && heldBy == null && holdTarget == null &&
            CurrentStance != Stance.Knockdown;
        internal Rect BodyBox => new Rect(transform.position.x - bodyHalfWidth, transform.position.y,
            bodyHalfWidth * 2f, IsCrouched ? .62f : .95f);
        public bool CanBeHit => Health > 0 && !thrown &&
            CurrentStance is not (Stance.Held or Stance.Knockdown or Stance.Rise);
        public bool CanBeThrown => CanBeHit && !IsCrouched && CurrentStance != Stance.Jump &&
            Phase != PunchPhase.Holding && reactionTime <= 0f;
        internal bool CanStartWaistHold => spritePack?.HasWaistHold == true && Phase == PunchPhase.Ready &&
            CanBeThrown && !HitPaused && CurrentStance != Stance.Land;
        public Rect Hurtbox => new Rect(transform.position.x - bodyHalfWidth, transform.position.y + 0.1f,
            bodyHalfWidth * 2f, IsCrouched ? 1.12f : 2.05f);
        public Rect Hitbox
        {
            get
            {
                float reach = spritePack != null ? spritePack.StrikeReachMultiplier : 1f;
                Vector2 size = new(punch.size.x * reach, punch.size.y);
                Vector2 center = (Vector2)transform.position + new Vector2(facing * punch.offset.x * reach, punch.offset.y);
                return new Rect(center - size / 2f, size);
            }
        }

        private void Awake()
        {
            spawnPosition = transform.position;
            fallbackSprite = artwork.sprite;
            baseColor = artwork.color;
            restRotation = artwork.transform.localRotation;
            restPosition = artwork.transform.localPosition;
            restSortingOrder = artwork.sortingOrder;
            motionBlur = new SpriteMotionBlur(artwork);
            SelectSpritePack(spritePack);
            ResetFighter();
        }

        internal void SelectSpritePack(FighterSpritePack pack)
        {
            spritePack = pack;
            restScale ??= artwork.transform.localScale;
            float scale = pack != null ? pack.ArtworkScale : 1f;
            artwork.transform.localScale = Vector3.Scale(restScale.Value, new Vector3(scale, scale, 1f));

            Sprite shadowSprite = pack != null ? pack.AirShadow : null;
            if (airShadow == null && shadowSprite != null)
            {
                airShadow = new GameObject("Air Shadow").AddComponent<SpriteRenderer>();
                airShadow.transform.SetParent(transform, false);
                airShadow.sharedMaterial = artwork.sharedMaterial;
                airShadow.sortingLayerID = artwork.sortingLayerID;
                airShadow.sortingOrder = artwork.sortingOrder - 1;
            }
            if (airShadow != null)
                airShadow.sprite = shadowSprite;

        }

        public void ResetFighter()
        {
            ClearMotionBlur();
            ReleaseWaistHold();
            heldBy?.ReleaseWaistHold();
            transform.position = spawnPosition;
            facing = faceLeftAtSpawn ? -1 : 1;
            punchTime = poseTime = hitStopTime = 0f;
            punchFatigue = punchFatigueDelay = 0f;
            hitFlashTime = reactionTime = recoilTime = 0f;
            impact = default;
            thrown = false;
            Health = MaxHealth;
            artwork.color = baseColor;
            landed = false;
            Phase = PunchPhase.Ready;
            CurrentPunch = PunchKind.None;
            CurrentStance = Stance.Idle;
            LastResult = "";
            UpdateSprite();
        }

        private void OnDisable()
        {
            ClearMotionBlur();
            ReleaseWaistHold();
            heldBy?.ReleaseWaistHold();
        }

        internal void ClearMotionBlur() => motionBlur?.Clear();

        internal void UpdateMotionBlur(bool visible, float deltaTime)
        {
            Vector3 stroke = Vector3.zero;
            if (visible && Phase == PunchPhase.Active && CurrentPunch is not (PunchKind.None or PunchKind.WaistHold))
            {
                float progress = Mathf.Clamp01((punchTime - punch.windup) / Mathf.Max(.01f, punch.active));
                Vector3 direction = CurrentPunch switch
                {
                    PunchKind.RisingUppercut => new Vector3(.16f * facing, .32f),
                    PunchKind.Uppercut => new Vector3(.15f * facing, .22f),
                    _ => new Vector3(.29f * facing, 0f)
                };
                stroke = direction * (1f - progress * progress);
            }
            motionBlur?.Update(visible, deltaTime, stroke);
        }

        private void OnDestroy()
        {
            if (Application.isPlaying && nearArmFrames != null)
                foreach (Sprite arm in nearArmFrames.Values)
                    Destroy(arm);
        }

        internal static bool BlocksAttack(Stance stance, FighterSpritePack.AttackLevel level) => stance switch
        {
            Stance.Guard => level is not (FighterSpritePack.AttackLevel.Low or FighterSpritePack.AttackLevel.Throw),
            Stance.CrouchGuard => level is not (FighterSpritePack.AttackLevel.BreakCrouch or FighterSpritePack.AttackLevel.Throw),
            _ => false
        };

        internal static int ScaleDamage(int damage) => damage > 0
            ? Mathf.Max(1, Mathf.RoundToInt(damage * DamageMultiplier)) : 0;

        public bool ReceiveAttack(int damage, FighterSpritePack.AttackLevel level, int attackDirection,
            float hitStop = 0f, Vector2? contact = null, float knockbackMultiplier = 1f)
        {
            ReleaseWaistHold();
            bool blocked = BlocksAttack(CurrentStance, level);
            bool isThrow = level == FighterSpritePack.AttackLevel.Throw;
            bool heavy = damage >= 17 || isThrow;
            int scaledDamage = ScaleDamage(damage);
            Health = Mathf.Max(0, Health - (blocked ? scaledDamage / 5 : scaledDamage));
            impactColor = blocked ? BlockFlash : new Color(1f, .64f, .43f);
            impact = new TrainingImpact
            {
                position = contact ?? Hurtbox.center, intensity = 1f, blocked = blocked, heavy = heavy
            };
            hitFlashTime = HitFlashSeconds;
            artwork.color = impactColor;
            LastResult = blocked ? "BLOCK" : "HURT";
            reactionTime = blocked ? BlockReactionSeconds : isThrow ? ThrowReactionSeconds :
                damage >= 22 ? .26f : heavy ? .22f : damage >= 12 ? .17f : .13f;
            recoilSpeed = attackDirection * (blocked ? 1f : (heavy ? 4.3f : 2f) * knockbackMultiplier);
            recoilTime = isThrow ? 0f : Mathf.Min(reactionTime, .10f);
            hitDirection = attackDirection;
            hitStopTime = Mathf.Max(hitStopTime, blocked ? hitStop * .6f : hitStop);
            if (!blocked)
            {
                facing = -attackDirection;
                Phase = PunchPhase.Ready;
                CurrentPunch = PunchKind.None;
                if (CurrentStance != Stance.Jump)
                    SetStance(!isThrow && IsCrouched ? Stance.Crouch : Stance.Idle, 0f);
            }
            if (isThrow)
            {
                thrown = true;
                throwStart = transform.position;
                throwDirection = attackDirection;
            }
            UpdateSprite();
            return blocked;
        }

        public void Step(float deltaTime, int direction, AttackButton attack, bool jumpPressed,
            bool crouchHeld, bool guardHeld, float leftEdge, float rightEdge, ITrainingHitTarget target,
            bool punchPairHeld = false)
        {
            if (Health == 0)
            {
                StepAfterRound(deltaTime, leftEdge, rightEdge);
                return;
            }
            if (AdvanceKnockdown(deltaTime, leftEdge, rightEdge))
                return;
            if (heldBy != null)
            {
                AdvanceHitFlash(deltaTime);
                if (spritePack?.HasRisingUppercut == true && attack == AttackButton.RisingUppercut)
                    CounterWaistHold();
                else if (heldBy.Phase == PunchPhase.Holding && jumpPressed && ++escapePresses >= WaistHoldEscapePresses)
                    heldBy.ReleaseWaistHold();
                return;
            }

            if (punchFatigue > 0f)
            {
                float elapsedAfterDelay = Mathf.Max(0f, deltaTime - punchFatigueDelay);
                punchFatigueDelay = Mathf.Max(0f, punchFatigueDelay - deltaTime);
                punchFatigue = Mathf.Max(0f, punchFatigue - elapsedAfterDelay / PunchFatigueDecaySeconds);
            }
            // The original direction key stays held even after the attacker turns around.
            bool holdingCombo = punchPairHeld && direction == waistHoldDirection;
            if (holdTarget != null)
            {
                if (holdingCombo)
                    AdvanceWaistHold(deltaTime);
                else
                    ReleaseWaistHold();
                return;
            }
            if (CurrentPunch == PunchKind.WaistHold && Phase is (PunchPhase.Windup or PunchPhase.Active) && !holdingCombo)
            {
                RecoverFromWaistHold();
                return;
            }
            if (AdvanceCombatLock(ref deltaTime, leftEdge, rightEdge))
                return;

            if (Phase != PunchPhase.Ready)
            {
                if (CurrentStance == Stance.Jump)
                    AdvanceJump(deltaTime, direction, leftEdge, rightEdge);
                AdvancePunch(deltaTime, target, leftEdge, rightEdge);
            }
            else
            {
                if (CurrentStance != Stance.Jump)
                    FaceTarget(target);
                if (attack == AttackButton.WaistHold && !punchPairHeld)
                    attack = AttackButton.None;
                PunchKind move = ResolveInput(direction, attack, crouchHeld, guardHeld, target);
                if (move != PunchKind.None && spritePack != null)
                    StartPunch(move);
                else
                    AdvanceStance(deltaTime, direction, leftEdge, rightEdge, jumpPressed, crouchHeld, guardHeld);
            }

            UpdateSprite();
        }

        internal void StepAfterRound(float deltaTime, float leftEdge, float rightEdge)
        {
            if (Health == 0)
            {
                if (CurrentStance != Stance.Knockout)
                    BeginFall(Stance.Knockout);
                AdvanceFall(deltaTime, leftEdge, rightEdge, .36f);
                return;
            }

            if (AdvanceKnockdown(deltaTime, leftEdge, rightEdge))
                return;
            if (AdvanceCombatLock(ref deltaTime, leftEdge, rightEdge))
                return;
            if (Phase != PunchPhase.Ready)
                AdvancePunch(deltaTime, null, leftEdge, rightEdge);
            if (CurrentStance == Stance.Jump)
                AdvanceJump(deltaTime, 0, leftEdge, rightEdge);
            UpdateSprite();
        }

        private void BeginFall(Stance stance)
        {
            ReleaseWaistHold();
            heldBy?.ReleaseWaistHold();
            fallStart = transform.position;
            Phase = PunchPhase.Ready;
            CurrentPunch = PunchKind.None;
            thrown = false;
            reactionTime = recoilTime = 0f;
            SetStance(stance, 0f);
            UpdateSprite();
        }

        private void AdvanceFall(float deltaTime, float leftEdge, float rightEdge, float distance)
        {
            if (AdvanceCombatLock(ref deltaTime, leftEdge, rightEdge))
                return;
            poseTime = Mathf.Min(poseTime + deltaTime, KnockoutSeconds);
            float fall = poseTime / KnockoutSeconds;
            float x = Mathf.Clamp(fallStart.x - facing * distance * fall,
                leftEdge + bodyHalfWidth, rightEdge - bodyHalfWidth);
            transform.position = new Vector3(x, Mathf.Lerp(fallStart.y, spawnPosition.y, fall), spawnPosition.z);
            UpdateSprite();
            Bounds bounds = artwork.bounds;
            float inset = Mathf.Min(bounds.extents.x, (rightEdge - leftEdge) * .5f);
            float visibleCenter = Mathf.Clamp(bounds.center.x, leftEdge + inset, rightEdge - inset);
            transform.position += Vector3.right * (visibleCenter - bounds.center.x);
        }

        private bool AdvanceKnockdown(float deltaTime, float leftEdge, float rightEdge)
        {
            if (CurrentStance == Stance.Knockdown)
            {
                AdvanceFall(deltaTime, leftEdge, rightEdge, 1.15f);
                if (poseTime >= KnockoutSeconds)
                    BeginRise();
                return true;
            }
            if (CurrentStance != Stance.Rise)
                return false;
            StepRise(deltaTime);
            return true;
        }

        internal void BeginRise()
        {
            SetStance(Stance.Rise, 0f);
            UpdateSprite();
        }

        internal void StepRise(float deltaTime)
        {
            if (CurrentStance != Stance.Rise)
                return;
            SetStance(Stance.Rise, deltaTime);
            if (poseTime >= RiseSeconds)
                SetStance(Stance.Idle, 0f);
            UpdateSprite();
        }

        private bool AdvanceCombatLock(ref float deltaTime, float leftEdge, float rightEdge)
        {
            if (HitPaused)
            {
                float frozen = Mathf.Min(deltaTime, hitStopTime);
                hitStopTime -= frozen;
                deltaTime -= frozen;
                if (deltaTime <= 0f)
                    return true;
            }

            AdvanceHitFlash(deltaTime);

            if (reactionTime <= 0f)
                return false;

            float reactionStep = Mathf.Min(reactionTime, deltaTime);
            reactionTime -= reactionStep;
            if (thrown)
            {
                float progress = 1f - reactionTime / ThrowReactionSeconds;
                float x = Mathf.Clamp(throwStart.x + throwDirection * progress * 1.25f,
                    leftEdge + bodyHalfWidth, rightEdge - bodyHalfWidth);
                transform.position = new Vector3(x, spawnPosition.y + 2.2f * progress * (1f - progress), spawnPosition.z);
                thrown = reactionTime > 0f;
                if (!thrown)
                    SetStance(Stance.Land, 0f);
            }
            else
            {
                if (recoilTime > 0f)
                {
                    float recoilStep = Mathf.Min(recoilTime, reactionStep);
                    MoveHorizontally(recoilSpeed * recoilStep, leftEdge, rightEdge);
                    recoilTime -= recoilStep;
                }
                if (CurrentStance == Stance.Jump)
                    AdvanceJump(reactionStep, 0, leftEdge, rightEdge);
            }
            UpdateSprite();
            return true;
        }

        private void AdvanceHitFlash(float deltaTime)
        {
            if (hitFlashTime <= 0f)
                return;
            hitFlashTime = Mathf.Max(0f, hitFlashTime - deltaTime);
            impact.intensity = hitFlashTime / HitFlashSeconds;
            artwork.color = Color.Lerp(baseColor, impactColor, impact.intensity);
        }

        private void FaceTarget(ITrainingHitTarget target)
        {
            if (target == null)
                return;
            float distance = target.Hurtbox.center.x - transform.position.x;
            if (distance != 0f)
                facing = distance > 0f ? 1 : -1;
        }

        private PunchKind ResolveInput(int direction, AttackButton attack, bool down, bool guard,
            ITrainingHitTarget target)
        {
            if (attack == AttackButton.None || guard || CurrentStance == Stance.Land)
                return PunchKind.None;
            if (attack == AttackButton.WaistHold)
                return CanStartWaistHold && !down && direction == facing ? PunchKind.WaistHold : PunchKind.None;
            if (attack == AttackButton.RisingUppercut)
                return spritePack?.HasRisingUppercut == true && CurrentStance != Stance.Jump
                    ? PunchKind.RisingUppercut : PunchKind.None;
            if (CurrentStance == Stance.Jump)
            {
                return attack switch
                {
                    AttackButton.LP or AttackButton.HP => PunchKind.JumpPunch,
                    AttackButton.LK or AttackButton.HK => PunchKind.JumpKick,
                    _ => PunchKind.None
                };
            }

            if (down)
            {
                return attack switch
                {
                    AttackButton.LP => PunchKind.CrouchPunch,
                    AttackButton.HP => PunchKind.Uppercut,
                    AttackButton.LK when spritePack?.HasCrouchLowKick == true => PunchKind.CrouchLowKick,
                    AttackButton.HK when spritePack?.HasCrouchHighKick == true => PunchKind.CrouchHighKick,
                    _ => PunchKind.None
                };
            }

            if (direction == facing && attack == AttackButton.LP && spritePack?.HasThrow == true && InThrowRange(target))
                return PunchKind.Throw;
            bool back = direction == -facing;
            return attack switch
            {
                AttackButton.LP => PunchKind.LowPunch,
                AttackButton.HP => PunchKind.HighPunch,
                AttackButton.LK => back ? PunchKind.Sweep : PunchKind.LowKick,
                _ => back ? PunchKind.Roundhouse : PunchKind.HighKick
            };
        }

        private void AdvanceStance(float deltaTime, int direction, float leftEdge, float rightEdge,
            bool jumpPressed, bool crouchHeld, bool guardHeld)
        {
            if (CurrentStance == Stance.Jump)
            {
                AdvanceJump(deltaTime, direction, leftEdge, rightEdge);
                return;
            }
            if (CurrentStance == Stance.Land)
            {
                poseTime += deltaTime;
                if (poseTime < landingSeconds)
                    return;
                SetStance(Stance.Idle, 0f);
            }

            if (guardHeld)
                SetStance(crouchHeld ? Stance.CrouchGuard : Stance.Guard, deltaTime);
            else if (crouchHeld)
                SetStance(Stance.Crouch, deltaTime);
            else if (jumpPressed)
                SetStance(Stance.Jump, 0f);
            else
            {
                bool moved = MoveHorizontally(direction * MoveSpeed * deltaTime, leftEdge, rightEdge);
                bool reverseWalk = moved && direction == -facing && spritePack?.ReverseWalkWhenBacking == true;
                SetStance(moved ? Stance.Walk : Stance.Idle, reverseWalk ? -deltaTime : deltaTime);
            }
        }

        private void AdvanceJump(float deltaTime, int direction, float leftEdge, float rightEdge)
        {
            float airStep = Mathf.Min(deltaTime, jumpSeconds - poseTime);
            MoveHorizontally(direction * MoveSpeed * .85f * airStep, leftEdge, rightEdge);
            poseTime += airStep;
            float progress = Mathf.Clamp01(poseTime / jumpSeconds);
            Vector3 position = transform.position;
            position.y = spawnPosition.y + 4f * jumpHeight * progress * (1f - progress);
            transform.position = position;
            if (progress >= 1f)
                SetStance(Stance.Land, deltaTime - airStep);
        }

        private bool MoveHorizontally(float distance, float leftEdge, float rightEdge)
        {
            Vector3 position = transform.position;
            float next = Mathf.Clamp(position.x + distance, leftEdge + bodyHalfWidth, rightEdge - bodyHalfWidth);
            if (Mathf.Approximately(next, position.x))
                return false;

            position.x = next;
            transform.position = position;
            return true;
        }

        internal void ResolveBodyCollision(Vector2 previousFeet, Rect obstacle, float leftEdge, float rightEdge)
        {
            if (!HasBodyCollision)
                return;

            Rect body = BodyBox;
            float center = obstacle.center.x;
            float previousSide = previousFeet.x - center;
            float currentSide = body.center.x - center;
            bool crossed = previousSide * currentSide < 0f;
            bool overlaps = body.Overlaps(obstacle);
            bool blockedCrossing = false;
            if (crossed)
            {
                float crossY = Mathf.Lerp(previousFeet.y, body.yMin, previousSide / (previousSide - currentSide));
                blockedCrossing = crossY < obstacle.yMax && crossY + body.height > obstacle.yMin;
            }
            if (!overlaps && !blockedCrossing)
                return;

            float minimum = leftEdge + bodyHalfWidth;
            float maximum = rightEdge - bodyHalfWidth;
            float left = obstacle.xMin - bodyHalfWidth;
            float right = obstacle.xMax + bodyHalfWidth;
            bool pushLeft = (blockedCrossing ? previousSide : currentSide) < 0f;
            // A landing against the wall may only have room on the other side.
            float x = pushLeft ? (left >= minimum ? left : right) : (right <= maximum ? right : left);
            Vector3 position = transform.position;
            position.x = Mathf.Clamp(x, minimum, maximum);
            transform.position = position;
        }

        private void SetStance(Stance stance, float deltaTime)
        {
            poseTime = CurrentStance == stance ? poseTime + deltaTime : deltaTime;
            CurrentStance = stance;
        }

        private FighterSpritePack.Move GetRuntimeMove(PunchKind kind)
        {
            FighterSpritePack.Move move = spritePack.GetMove(kind);
            float multiplier = spritePack.AttackTimingMultiplier;
            move.windup = spritePack.WindupOverride > 0f ? spritePack.WindupOverride : move.windup * .5f * multiplier;
            move.recovery *= .80f;
            if (AccumulatesPunchFatigue(kind))
                move.recovery = move.recovery * .85f + Mathf.Max(0f, punchFatigue - 1f) * .02f;
            move.recovery = spritePack.RecoveryOverride > 0f ? spritePack.RecoveryOverride : move.recovery * multiplier;
            move.offset.y += spritePack.GetHitHeightOffset(kind);
            return move;
        }

        private static bool AccumulatesPunchFatigue(PunchKind kind) =>
            kind is PunchKind.LowPunch or PunchKind.HighPunch or PunchKind.CrouchPunch or
                PunchKind.Uppercut or PunchKind.JumpPunch or PunchKind.RisingUppercut;

        private void StartPunch(PunchKind kind)
        {
            CurrentPunch = kind;
            if (kind == PunchKind.WaistHold)
                waistHoldDirection = facing;
            punch = GetRuntimeMove(kind);
            if (spritePack.RecoveryOverride <= 0f && AccumulatesPunchFatigue(kind))
            {
                punchFatigue = Mathf.Min(MaxPunchFatigue, punchFatigue + 1f);
                punchFatigueDelay = PunchFatigueGrace;
            }
            if (CurrentStance != Stance.Jump)
                SetStance(kind is PunchKind.CrouchPunch or PunchKind.Sweep or PunchKind.CrouchLowKick or
                    PunchKind.CrouchHighKick ? Stance.Crouch : Stance.Idle, 0f);
            punchTime = 0f;
            landed = false;
            LastResult = "";
            Phase = PunchPhase.Windup;
        }

        private bool InThrowRange(ITrainingHitTarget target)
        {
            if (target == null || !target.CanBeThrown)
                return false;
            float ahead = (target.Hurtbox.center.x - transform.position.x) * facing;
            return ahead >= 0f && ahead <= ThrowRange;
        }

        private void AdvancePunch(float deltaTime, ITrainingHitTarget target, float leftEdge, float rightEdge)
        {
            float activeEnd = punch.windup + punch.active;
            float next = punchTime + deltaTime;
            bool isThrow = CurrentPunch == PunchKind.Throw;
            // Check the interval even when a slow frame skips past the active pose.
            bool canConnect = target != null && target.CanBeHit && !landed &&
                punchTime < activeEnd && next >= punch.windup;
            if (CurrentPunch == PunchKind.WaistHold)
            {
                if (canConnect && target is IWaistHoldTarget holdable && holdable.Health > 0 && InThrowRange(holdable))
                {
                    StartWaistHold(holdable, leftEdge, rightEdge);
                    return;
                }
            }
            else if (canConnect && (isThrow ? InThrowRange(target) : Hitbox.Overlaps(target.Hurtbox)))
            {
                float hitStop = punch.hitStop * (punch.damage >= 17 && !isThrow ? 1.5f : 1f);
                Vector2 contact = isThrow ? target.Hurtbox.center : TrainingImpact.ContactPoint(Hitbox, target.Hurtbox);
                float knockback = CurrentPunch == PunchKind.RisingUppercut ? RisingUppercutKnockback : 1f;
                bool blocked = target.ReceiveAttack(punch.damage, punch.level, facing, hitStop, contact, knockback);
                landed = true;
                LastResult = blocked ? "BLOCK" : "HIT";
                if (hitStop > 0f)
                {
                    punchTime = Mathf.Max(punchTime, punch.windup);
                    Phase = PunchPhase.Active;
                    hitStopTime = blocked ? hitStop * .6f : hitStop;
                    return;
                }
            }

            punchTime = next;
            if (next < punch.windup)
                Phase = PunchPhase.Windup;
            else if (next < activeEnd)
                Phase = PunchPhase.Active;
            else
            {
                if (!landed)
                    LastResult = "MISS";
                Phase = next < activeEnd + punch.recovery ? PunchPhase.Recovery : PunchPhase.Ready;
            }
        }

        private void StartWaistHold(IWaistHoldTarget target, float leftEdge, float rightEdge)
        {
            holdCrossStart = transform.position.x;
            float rearX = target.Hurtbox.center.x + facing * WaistHoldSpacing;
            holdCrossEnd = Mathf.Clamp(rearX, leftEdge + bodyHalfWidth, rightEdge - bodyHalfWidth);
            holdTarget = target;
            landed = true;
            Phase = PunchPhase.Crossing;
            punchTime = 0f;
            // Make room for the pair at the edge while keeping the same final spacing.
            target.BeginWaistHold(this, holdCrossEnd - rearX);
        }

        private void CounterWaistHold()
        {
            TrainingFighter holder = heldBy;
            holder.ReleaseWaistHold();
            FaceTarget(holder);
            StartPunch(PunchKind.RisingUppercut);

            float hitStop = punch.hitStop * 1.5f;
            holder.ReceiveAttack(punch.damage, punch.level, facing, hitStop, holder.Hurtbox.center);
            if (holder.Health > 0)
                holder.BeginFall(Stance.Knockdown);

            landed = true;
            LastResult = "HIT";
            punchTime = punch.windup;
            Phase = PunchPhase.Active;
            hitStopTime = hitStop;
            UpdateSprite();
        }

        private void AdvanceWaistHold(float deltaTime)
        {
            AdvanceHitFlash(deltaTime);
            if (Phase == PunchPhase.Crossing)
            {
                float crossingStep = Mathf.Min(deltaTime, WaistHoldCrossSeconds - punchTime);
                punchTime += crossingStep;
                Vector3 position = transform.position;
                position.x = Mathf.SmoothStep(holdCrossStart, holdCrossEnd, punchTime / WaistHoldCrossSeconds);
                transform.position = position;
                FaceTarget(holdTarget);
                if (punchTime < WaistHoldCrossSeconds)
                {
                    UpdateSprite();
                    return;
                }

                Phase = PunchPhase.Holding;
                punchTime = 0f;
                deltaTime -= crossingStep;
            }
            int previousTick = Mathf.FloorToInt(punchTime / WaistHoldTickSeconds);
            punchTime += deltaTime;
            int ticks = Mathf.FloorToInt(punchTime / WaistHoldTickSeconds) - previousTick;
            if (ticks > 0)
                holdTarget.ApplyWaistHoldDamage(ticks * ScaleDamage(punch.damage));
            if (holdTarget.Health <= 0)
                ReleaseWaistHold();
            else
                UpdateSprite();
        }

        internal void ReleaseWaistHold()
        {
            if (holdTarget == null)
                return;
            IWaistHoldTarget target = holdTarget;
            holdTarget = null;
            target.EndWaistHold();
            RecoverFromWaistHold();
        }

        private void RecoverFromWaistHold()
        {
            Phase = PunchPhase.Recovery;
            punchTime = punch.windup + punch.active;
            UpdateSprite();
        }

        void IWaistHoldTarget.BeginWaistHold(TrainingFighter holder, float shiftX)
        {
            heldBy = holder;
            transform.position += Vector3.right * shiftX;
            escapePresses = 0;
            facing = -holder.Facing;
            Phase = PunchPhase.Ready;
            CurrentPunch = PunchKind.None;
            hitStopTime = hitFlashTime = reactionTime = recoilTime = 0f;
            impact = default;
            artwork.color = baseColor;
            LastResult = "";
            SetStance(Stance.Held, 0f);
            UpdateSprite();
        }

        void IWaistHoldTarget.ApplyWaistHoldDamage(int damage)
        {
            Health = Mathf.Max(0, Health - damage);
            hitFlashTime = HitFlashSeconds;
            impactColor = new Color(1f, .78f, .60f);
            impact = new TrainingImpact { position = Hurtbox.center, intensity = 1f };
            artwork.color = impactColor;
        }

        void IWaistHoldTarget.EndWaistHold()
        {
            heldBy = null;
            SetStance(Stance.Idle, 0f);
            UpdateSprite();
        }

        [System.Serializable]
        internal struct NetworkPose
        {
            public float x, y, punchTime, poseTime, reactionTime, recovery, punchFatigue;
            public int health, facing, hitDirection;
            public PunchKind move;
            public PunchPhase phase;
            public Stance stance;
            public bool thrown;
            public Color color;
            public string result;
            public TrainingImpact impact;
        }

        internal NetworkPose CapturePose() => new()
        {
            x = transform.position.x, y = transform.position.y, punchTime = punchTime, poseTime = poseTime,
            health = Health, facing = facing, move = CurrentPunch, phase = Phase, stance = CurrentStance,
            thrown = thrown, color = artwork.color, result = LastResult,
            reactionTime = reactionTime, hitDirection = hitDirection, impact = impact,
            recovery = punch.recovery, punchFatigue = punchFatigue
        };

        internal void ApplyPose(NetworkPose pose)
        {
            transform.position = new Vector3(pose.x, pose.y, spawnPosition.z);
            Health = Mathf.Clamp(pose.health, 0, MaxHealth);
            facing = pose.facing < 0 ? -1 : 1;
            CurrentPunch = pose.move;
            Phase = pose.phase;
            CurrentStance = pose.stance;
            punchTime = pose.punchTime;
            poseTime = pose.poseTime;
            thrown = pose.thrown;
            artwork.color = pose.color;
            LastResult = pose.result;
            reactionTime = pose.reactionTime;
            punchFatigue = Mathf.Clamp(pose.punchFatigue, 0f, MaxPunchFatigue);
            hitDirection = pose.hitDirection;
            impact = pose.impact;
            if (CurrentPunch != PunchKind.None && spritePack != null)
            {
                punch = GetRuntimeMove(CurrentPunch);
                if (pose.recovery > 0f)
                    punch.recovery = pose.recovery;
            }
            UpdateSprite();
        }

        private void UpdateSprite()
        {
            Sprite[] frames;
            float frame;
            if (Phase == PunchPhase.Ready)
            {
                frames = spritePack?.GetStanceFrames(CurrentStance);
                int count = frames?.Length ?? 0;
                frame = CurrentStance switch
                {
                    Stance.Walk => Mathf.Repeat(
                        poseTime * walkFramesPerSecond * (spritePack?.WalkFrameRateMultiplier ?? 1f),
                        Mathf.Max(1, count)),
                    Stance.Crouch or Stance.CrouchGuard => poseTime / CrouchPoseSeconds,
                    Stance.Jump => poseTime / jumpSeconds * count,
                    Stance.Land => poseTime / landingSeconds * count,
                    Stance.Knockout or Stance.Knockdown => poseTime / KnockoutSeconds * count,
                    Stance.Rise => poseTime / RiseSeconds * count,
                    _ => poseTime * idleFramesPerSecond % Mathf.Max(1, count)
                };
            }
            else
            {
                frames = spritePack?.GetPunchFrames(CurrentPunch, Phase);
                int count = frames?.Length ?? 0;
                frame = Phase switch
                {
                    PunchPhase.Windup => punchTime / punch.windup * count,
                    PunchPhase.Active => (punchTime - punch.windup) / punch.active * count,
                    PunchPhase.Crossing => punchTime / WaistHoldCrossSeconds * count,
                    PunchPhase.Holding => punchTime * 4f % Mathf.Max(1, count),
                    _ => (punchTime - punch.windup - punch.active) / punch.recovery * count
                };
            }

            Sprite sprite = frames != null && frames.Length > 0
                ? frames[Mathf.Clamp(Mathf.FloorToInt(frame), 0, frames.Length - 1)]
                : null;
            Sprite idlePose = spritePack?.IdlePose;
            if (CurrentStance == Stance.Held && spritePack?.WaistHeldPose is Sprite heldPose)
                sprite = heldPose;
            if ((thrown || (InHitStun && impact.heavy && !IsCrouched)) && spritePack?.ThrowReaction != null)
                sprite = spritePack.ThrowReaction;
            artwork.sprite = sprite ? sprite : idlePose ? idlePose : fallbackSprite;
            artwork.flipX = facing < 0;
            bool occludedHold = UpdateWaistHoldOcclusion();
            artwork.sortingOrder = Phase switch
            {
                PunchPhase.Crossing => restSortingOrder - 4,
                PunchPhase.Holding when occludedHold => restSortingOrder - 4,
                PunchPhase.Holding => restSortingOrder + 4,
                _ => restSortingOrder
            };
            float lean = InBlockStun ? 8f : InHitStun ? impact.heavy ? 13f : 18f : 0f;
            float tilt = -hitDirection * lean * Mathf.Clamp01(reactionTime / .13f);
            float lying = 0f;
            if (!sprite && CurrentStance is (Stance.Knockout or Stance.Knockdown))
                lying = Mathf.SmoothStep(0f, 1f, poseTime / KnockoutSeconds);
            else if (!sprite && CurrentStance == Stance.Rise)
            {
                lying = 1f - Mathf.SmoothStep(0f, 1f, poseTime / (RiseSeconds * .72f));
                if (poseTime >= RiseSeconds * .42f && poseTime < RiseSeconds * .82f &&
                    spritePack?.GetStanceFrames(Stance.Crouch) is { Length: > 0 } crouch)
                    artwork.sprite = crouch[crouch.Length - 1] ? crouch[crouch.Length - 1] : artwork.sprite;
            }
            artwork.transform.localRotation = restRotation * Quaternion.Euler(0f, 0f, tilt + facing * 90f * lying);
            float lift = 0f;
            if (CurrentPunch == PunchKind.RisingUppercut && Phase is (PunchPhase.Active or PunchPhase.Recovery))
            {
                float descent = Mathf.Clamp01((punchTime - punch.windup - punch.active) / punch.recovery);
                lift = .35f * (1f - descent);
            }
            artwork.transform.localPosition = restPosition + new Vector3(facing * .42f * lying, .3f * lying + lift, 0f);

            if (airShadow != null)
            {
                airShadow.enabled = CurrentStance == Stance.Jump || thrown;
                airShadow.transform.localPosition = Vector3.down * (transform.position.y - spawnPosition.y);
                airShadow.flipX = artwork.flipX;
            }
        }

        private bool UpdateWaistHoldOcclusion()
        {
            Sprite frame = artwork.sprite;
            Rect region = spritePack != null ? spritePack.WaistHoldNearArm : default;
            if (Phase != PunchPhase.Holding || frame == null || frame.packed ||
                region.width <= 0f || region.height <= 0f || region.xMin < 0f || region.yMin < 0f ||
                region.xMax > frame.rect.width || region.yMax > frame.rect.height)
            {
                if (nearArmArtwork != null)
                    nearArmArtwork.enabled = false;
                return false;
            }

            if (nearArmArtwork == null)
            {
                nearArmArtwork = new GameObject("Waist Hold Near Arm").AddComponent<SpriteRenderer>();
                nearArmArtwork.transform.SetParent(artwork.transform, false);
                nearArmArtwork.sharedMaterial = artwork.sharedMaterial;
                nearArmArtwork.sortingLayerID = artwork.sortingLayerID;
                nearArmArtwork.sortingOrder = restSortingOrder + 4;
                nearArmFrames = new Dictionary<Sprite, Sprite>();
            }

            if (!nearArmFrames.TryGetValue(frame, out Sprite arm))
            {
                // Both draws sample the same frame texture, so the arm lines up with the sleeve.
                Rect crop = new Rect(frame.rect.position + region.position, region.size);
                arm = Sprite.Create(frame.texture, crop, Vector2.one * .5f, frame.pixelsPerUnit, 0, SpriteMeshType.FullRect);
                nearArmFrames.Add(frame, arm);
            }

            Vector2 offset = (region.center - frame.pivot) / frame.pixelsPerUnit;
            nearArmArtwork.transform.localPosition = new Vector3(offset.x * facing, offset.y, 0f);
            nearArmArtwork.sprite = arm;
            nearArmArtwork.flipX = artwork.flipX;
            nearArmArtwork.color = artwork.color;
            nearArmArtwork.enabled = true;
            return true;
        }
    }
}
