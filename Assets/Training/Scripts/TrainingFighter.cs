using UnityEngine;

namespace Webbox.Training
{
    public interface ITrainingHitTarget
    {
        Rect Hurtbox { get; }
        int Health { get; }
        int MaxHealth { get; }
        bool CanBeThrown { get; }
        bool ReceiveAttack(int damage, FighterSpritePack.AttackLevel level, int attackDirection);
    }

    public sealed class TrainingFighter : MonoBehaviour, ITrainingHitTarget
    {
        public enum PunchPhase { Ready, Windup, Active, Recovery }
        public enum PunchKind
        {
            None, LowPunch, HighPunch, LowKick, HighKick, CrouchPunch, Uppercut,
            Sweep, Roundhouse, JumpPunch, JumpKick, Signature, CrouchLowKick, CrouchHighKick, Throw
        }

        public enum AttackButton { None, LP, HP, LK, HK }
        public enum Stance { Idle, Walk, Guard, Crouch, CrouchGuard, Jump, Land }

        private enum CommandProgress { None, Down, Forward }
        private const float CrouchPoseSeconds = 0.09f;
        private const float ThrowRange = 0.86f;
        private const float ThrowReactionSeconds = .35f;
        internal const float BlockReactionSeconds = .12f;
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
        private Color baseColor;
        private const float HitFlashSeconds = 0.15f;
        private float hitFlashTime;
        private float reactionTime;
        private bool thrown;
        private Color impactColor;
        private Vector3 throwStart;
        private int throwDirection;
        private FighterSpritePack.Move punch;
        private CommandProgress command;
        private float commandTime;
        private int previousDirection;
        private bool previousDown;
        private int facing = 1;
        private float punchTime;
        private float poseTime;
        private float hitStopTime;
        private bool landed;

        public PunchPhase Phase { get; private set; }
        public PunchKind CurrentPunch { get; private set; }
        public Stance CurrentStance { get; private set; }
        internal FighterSpritePack SpritePack => spritePack;
        public string LastResult { get; private set; }
        public bool HitPaused => hitStopTime > 0f;
        public FighterSpritePack.AttackLevel CurrentLevel => punch.level;
        public int Facing => facing;
        public int MaxHealth => 100;
        public int Health { get; private set; }
        private bool IsCrouched => CurrentStance is Stance.Crouch or Stance.CrouchGuard;
        public bool CanBeThrown => !IsCrouched && CurrentStance != Stance.Jump && reactionTime <= 0f;
        internal bool IsThrown => thrown;
        public Rect Hurtbox => new Rect(transform.position.x - bodyHalfWidth, transform.position.y + 0.1f,
            bodyHalfWidth * 2f, IsCrouched ? 1.12f : 2.05f);
        public Rect Hitbox => new Rect(
            (Vector2)transform.position + new Vector2(facing * punch.offset.x, punch.offset.y) - punch.size / 2f,
            punch.size);

        private void Awake()
        {
            spawnPosition = transform.position;
            fallbackSprite = artwork.sprite;
            baseColor = artwork.color;
            SelectSpritePack(spritePack);
            ResetFighter();
        }

        internal void SelectSpritePack(FighterSpritePack pack)
        {
            spritePack = pack;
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
            transform.position = spawnPosition;
            facing = faceLeftAtSpawn ? -1 : 1;
            punchTime = poseTime = hitStopTime = commandTime = 0f;
            command = CommandProgress.None;
            previousDirection = 0;
            previousDown = false;
            hitFlashTime = reactionTime = 0f;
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

        internal static bool BlocksAttack(Stance stance, FighterSpritePack.AttackLevel level) => stance switch
        {
            Stance.Guard => level is not (FighterSpritePack.AttackLevel.Low or FighterSpritePack.AttackLevel.Throw),
            Stance.CrouchGuard => level is not (FighterSpritePack.AttackLevel.BreakCrouch or FighterSpritePack.AttackLevel.Throw),
            _ => false
        };

        public bool ReceiveAttack(int damage, FighterSpritePack.AttackLevel level, int attackDirection)
        {
            bool blocked = BlocksAttack(CurrentStance, level);
            Health = Mathf.Max(0, Health - (blocked ? damage / 5 : damage));
            impactColor = blocked ? BlockFlash : new Color(1f, .54f, .33f);
            hitFlashTime = HitFlashSeconds;
            artwork.color = impactColor;
            LastResult = blocked ? "BLOCK" : "HURT";
            if (blocked)
                reactionTime = BlockReactionSeconds;
            else if (level == FighterSpritePack.AttackLevel.Throw)
            {
                thrown = true;
                throwStart = transform.position;
                throwDirection = attackDirection;
                reactionTime = ThrowReactionSeconds;
                hitStopTime = 0f;
                Phase = PunchPhase.Ready;
                CurrentPunch = PunchKind.None;
                command = CommandProgress.None;
                SetStance(Stance.Idle, 0f);
            }
            UpdateSprite();
            return blocked;
        }

        public void Step(float deltaTime, int direction, AttackButton attack, bool jumpPressed,
            bool crouchHeld, bool guardHeld, float leftEdge, float rightEdge, ITrainingHitTarget target)
        {
            bool directionPressed = direction != 0 && direction != previousDirection;
            bool downPressed = crouchHeld && !previousDown;
            previousDirection = direction;
            previousDown = crouchHeld;
            if (hitFlashTime > 0f)
            {
                hitFlashTime = Mathf.Max(0f, hitFlashTime - deltaTime);
                artwork.color = Color.Lerp(baseColor, impactColor, hitFlashTime / HitFlashSeconds);
            }

            if (reactionTime > 0f)
            {
                reactionTime = Mathf.Max(0f, reactionTime - deltaTime);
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
                UpdateSprite();
                return;
            }

            if (Phase != PunchPhase.Ready)
            {
                if (CurrentStance == Stance.Jump)
                    AdvanceJump(Mathf.Max(0f, deltaTime - hitStopTime), direction, leftEdge, rightEdge);
                AdvancePunch(deltaTime, target);
            }
            else
            {
                if (CurrentStance != Stance.Jump)
                    FaceTarget(target);
                PunchKind move = ResolveInput(deltaTime, direction, directionPressed, downPressed, attack,
                    crouchHeld, guardHeld, target);
                if (move != PunchKind.None && spritePack != null)
                    StartPunch(move);
                else
                    AdvanceStance(deltaTime, direction, leftEdge, rightEdge, jumpPressed, crouchHeld, guardHeld);
            }

            UpdateSprite();
        }

        private void FaceTarget(ITrainingHitTarget target)
        {
            if (target == null)
                return;
            float distance = target.Hurtbox.center.x - transform.position.x;
            if (distance == 0f)
                return;
            int nextFacing = distance > 0f ? 1 : -1;
            if (nextFacing != facing)
                command = CommandProgress.None;
            facing = nextFacing;
        }

        private PunchKind ResolveInput(float deltaTime, int direction, bool directionPressed, bool downPressed,
            AttackButton attack, bool down, bool guard, ITrainingHitTarget target)
        {
            if (guard || CurrentStance == Stance.Land)
            {
                command = CommandProgress.None;
                return PunchKind.None;
            }
            if (CurrentStance == Stance.Jump)
            {
                command = CommandProgress.None;
                return attack switch
                {
                    AttackButton.LP or AttackButton.HP => PunchKind.JumpPunch,
                    AttackButton.LK or AttackButton.HK => PunchKind.JumpKick,
                    _ => PunchKind.None
                };
            }

            commandTime -= deltaTime;
            if (commandTime <= 0f)
                command = CommandProgress.None;

            // An attack uses the sequence completed on earlier frames, never the directions in its own frame.
            if (attack != AttackButton.None)
            {
                bool signatureReady = command == CommandProgress.Forward && !down &&
                    direction != -facing;
                command = CommandProgress.None;
                if (signatureReady && attack == AttackButton.LP)
                    return PunchKind.Signature;
                if (down)
                    return attack switch
                    {
                        AttackButton.LP => PunchKind.CrouchPunch,
                        AttackButton.HP => PunchKind.Uppercut,
                        AttackButton.LK when spritePack?.HasCrouchLowKick == true => PunchKind.CrouchLowKick,
                        AttackButton.HK when spritePack?.HasCrouchHighKick == true => PunchKind.CrouchHighKick,
                        _ => PunchKind.None
                    };
                if (direction == facing && attack == AttackButton.LP && spritePack != null &&
                    spritePack.HasThrow && InThrowRange(target))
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

            if (downPressed && !directionPressed)
            {
                command = CommandProgress.Down;
                commandTime = spritePack != null ? spritePack.SignatureWindow : 0f;
            }
            else if (directionPressed)
            {
                command = command == CommandProgress.Down && direction == facing && !down
                    ? CommandProgress.Forward : CommandProgress.None;
            }
            return PunchKind.None;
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
            {
                command = CommandProgress.None;
                SetStance(Stance.Jump, 0f);
            }
            else
            {
                bool moved = MoveHorizontally(direction * moveSpeed * deltaTime, leftEdge, rightEdge);
                SetStance(moved ? Stance.Walk : Stance.Idle, deltaTime);
            }
        }

        private void AdvanceJump(float deltaTime, int direction, float leftEdge, float rightEdge)
        {
            float airStep = Mathf.Min(deltaTime, jumpSeconds - poseTime);
            MoveHorizontally(direction * moveSpeed * .85f * airStep, leftEdge, rightEdge);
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

        private void SetStance(Stance stance, float deltaTime)
        {
            poseTime = CurrentStance == stance ? poseTime + deltaTime : deltaTime;
            CurrentStance = stance;
        }

        private void StartPunch(PunchKind kind)
        {
            CurrentPunch = kind;
            punch = spritePack.GetMove(kind);
            punch.offset.y += spritePack.GetHitHeightOffset(kind);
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

        private void AdvancePunch(float deltaTime, ITrainingHitTarget target)
        {
            if (HitPaused)
            {
                float frozen = Mathf.Min(deltaTime, hitStopTime);
                hitStopTime -= frozen;
                deltaTime -= frozen;
                if (deltaTime <= 0f)
                    return;
            }

            float activeEnd = punch.windup + punch.active;
            float next = punchTime + deltaTime;
            // Check the interval even when a slow frame skips past the active pose.
            if (target != null && !landed && punchTime < activeEnd && next >= punch.windup &&
                (CurrentPunch == PunchKind.Throw ? InThrowRange(target) : Hitbox.Overlaps(target.Hurtbox)))
            {
                bool blocked = target.ReceiveAttack(punch.damage, punch.level, facing);
                landed = true;
                LastResult = blocked ? "BLOCK" : "HIT";
                if (punch.hitStop > 0f)
                {
                    punchTime = Mathf.Max(punchTime, punch.windup);
                    Phase = PunchPhase.Active;
                    hitStopTime = punch.hitStop;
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
                    Stance.Walk => poseTime * walkFramesPerSecond % Mathf.Max(1, count),
                    Stance.Crouch or Stance.CrouchGuard => poseTime / CrouchPoseSeconds,
                    Stance.Jump => poseTime / jumpSeconds * count,
                    Stance.Land => poseTime / landingSeconds * count,
                    _ => poseTime * idleFramesPerSecond % Mathf.Max(1, count)
                };
            }
            else
            {
                frames = spritePack?.GetPunchFrames(CurrentPunch, Phase);
                float progress = Phase switch
                {
                    PunchPhase.Windup => punchTime / punch.windup,
                    PunchPhase.Active => (punchTime - punch.windup) / punch.active,
                    _ => (punchTime - punch.windup - punch.active) / punch.recovery
                };
                frame = progress * (frames?.Length ?? 0);
            }

            Sprite sprite = frames != null && frames.Length > 0
                ? frames[Mathf.Clamp(Mathf.FloorToInt(frame), 0, frames.Length - 1)]
                : null;
            Sprite idlePose = spritePack?.IdlePose;
            if (thrown && spritePack?.ThrowReaction != null)
                sprite = spritePack.ThrowReaction;
            artwork.sprite = sprite ? sprite : idlePose ? idlePose : fallbackSprite;
            artwork.flipX = facing < 0;

            if (airShadow != null)
            {
                airShadow.enabled = CurrentStance == Stance.Jump || thrown;
                airShadow.transform.localPosition = Vector3.down * (transform.position.y - spawnPosition.y);
                airShadow.flipX = artwork.flipX;
            }
        }
    }
}
