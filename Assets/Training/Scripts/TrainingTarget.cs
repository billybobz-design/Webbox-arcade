using UnityEngine;

namespace Webbox.Training
{
    public sealed class TrainingTarget : MonoBehaviour, IWaistHoldTarget
    {
        [SerializeField] private SpriteRenderer artwork;
        [SerializeField] private SpriteRenderer impact;
        [SerializeField, Min(1)] private int maxHealth = 100;
        [SerializeField, Min(0.01f)] private float flashSeconds = 0.15f;
        [SerializeField] private Vector2 hurtOffset = new Vector2(0f, 1.08f);
        [SerializeField] private Vector2 hurtSize = new Vector2(1.02f, 1.98f);

        private Color baseColor;
        private SpriteMotionBlur motionBlur;
        private Quaternion restRotation;
        private float flashTime;
        private float recoil;
        private float pushSpeed;
        private float pushTime;
        private Color impactColor;
        private Vector3 restPosition;
        private Vector3 spawnPosition;
        private TrainingImpact feedback;
        private TrainingFighter.Stance guard;
        private int probeIndex;
        private float probeTime;
        private int probeDirection;
        private bool probeResolved;
        private TrainingFighter heldBy;
        private static readonly (FighterSpritePack.AttackLevel Level, float Height, string Name)[] Probes =
        {
            (FighterSpritePack.AttackLevel.Mid, 1.04f, "中段"),
            (FighterSpritePack.AttackLevel.Low, .45f, "下段"),
            (FighterSpritePack.AttackLevel.BreakCrouch, 1.12f, "过顶")
        };

        public int MaxHealth => maxHealth;
        public int Health { get; private set; }
        internal Sprite PreviewSprite => artwork.sprite;
        internal Sprite ImpactSprite => impact.sprite;
        internal TrainingImpact Impact => feedback;
        public bool CanBeHit => !IsHeld;
        internal bool IsHeld => heldBy != null;
        internal Rect BodyBox => new Rect(Hurtbox.center.x - .36f, transform.position.y, .72f,
            guard == TrainingFighter.Stance.CrouchGuard ? .62f : .95f);
        internal string GuardName => guard switch
        {
            TrainingFighter.Stance.Guard => "站防",
            TrainingFighter.Stance.CrouchGuard => "蹲防",
            _ => "无防"
        };
        internal string ProbeName => Probes[probeIndex].Name;
        internal bool PreparingProbe => probeTime > .13f;
        public bool CanBeThrown => !IsHeld && guard != TrainingFighter.Stance.CrouchGuard &&
            (flashTime <= 0f || Mathf.Abs(recoil) < 20f);
        public Rect Hurtbox
        {
            get
            {
                Rect box = new Rect((Vector2)transform.position + hurtOffset - hurtSize / 2f, hurtSize);
                if (guard == TrainingFighter.Stance.CrouchGuard)
                    box.height *= .56f;
                return box;
            }
        }

        private void Awake()
        {
            baseColor = artwork.color;
            restPosition = artwork.transform.localPosition;
            spawnPosition = transform.position;
            restRotation = artwork.transform.localRotation;
            motionBlur = new SpriteMotionBlur(artwork);
            impact.enabled = false;
            ResetTarget();
        }

        public void ResetTarget()
        {
            motionBlur?.Clear();
            heldBy?.ReleaseWaistHold();
            transform.position = spawnPosition;
            Health = MaxHealth;
            flashTime = 0f;
            recoil = pushTime = 0f;
            guard = TrainingFighter.Stance.Idle;
            probeIndex = 0;
            probeTime = 0f;
            feedback = default;
            UpdateAppearance();
        }

        private void OnDisable()
        {
            motionBlur?.Clear();
            heldBy?.ReleaseWaistHold();
        }

        internal void UpdateMotionBlur(bool visible, float deltaTime) => motionBlur?.Update(visible, deltaTime);

        public bool ReceiveAttack(int damage, FighterSpritePack.AttackLevel level, int attackDirection,
            float hitStop = 0f, Vector2? contact = null, float knockbackMultiplier = 1f)
        {
            bool blocked = TrainingFighter.BlocksAttack(guard, level);
            bool thrown = level == FighterSpritePack.AttackLevel.Throw;
            int scaledDamage = TrainingFighter.ScaleDamage(damage);
            Health = Mathf.Max(0, Health - (blocked ? scaledDamage / 5 : scaledDamage));
            flashTime = flashSeconds;
            impactColor = blocked ? TrainingFighter.BlockFlash : new Color(1f, .54f, .33f);
            recoil = attackDirection * (blocked ? 3f : thrown ? 25f : damage >= 17 ? 12f : 5f);
            pushTime = !blocked && knockbackMultiplier > 1f ? .10f : 0f;
            pushSpeed = attackDirection * 4.3f * knockbackMultiplier;
            feedback = new TrainingImpact
            {
                position = contact ?? Hurtbox.center, intensity = 1f, blocked = blocked, heavy = damage >= 17 || thrown
            };
            if (!blocked)
                probeTime = 0f;
            UpdateAppearance();
            return blocked;
        }

        internal void CycleGuard()
        {
            if (IsHeld)
                return;
            guard = guard switch
            {
                TrainingFighter.Stance.Idle => TrainingFighter.Stance.Guard,
                TrainingFighter.Stance.Guard => TrainingFighter.Stance.CrouchGuard,
                _ => TrainingFighter.Stance.Idle
            };
            UpdateAppearance();
        }

        internal void StartProbe(TrainingFighter fighter)
        {
            if (IsHeld)
            {
                heldBy.ReleaseWaistHold();
                return;
            }
            if (probeTime > 0f)
                return;
            probeTime = .55f;
            probeResolved = false;
            probeDirection = fighter.transform.position.x < transform.position.x ? -1 : 1;
        }

        void IWaistHoldTarget.BeginWaistHold(TrainingFighter holder, float shiftX)
        {
            heldBy = holder;
            transform.position += Vector3.right * shiftX;
            probeTime = flashTime = recoil = pushTime = 0f;
            feedback = default;
            guard = TrainingFighter.Stance.Idle;
            UpdateAppearance();
        }

        void IWaistHoldTarget.ApplyWaistHoldDamage(int damage)
        {
            Health = Mathf.Max(0, Health - damage);
            flashTime = flashSeconds;
            impactColor = new Color(1f, .78f, .60f);
            feedback = new TrainingImpact { position = Hurtbox.center, intensity = 1f };
            UpdateAppearance();
        }

        void IWaistHoldTarget.EndWaistHold()
        {
            heldBy = null;
            UpdateAppearance();
        }

        public void Step(float deltaTime, TrainingFighter fighter, float leftEdge, float rightEdge)
        {
            if (pushTime > 0f)
            {
                float step = Mathf.Min(deltaTime, pushTime);
                pushTime -= step;
                Rect body = BodyBox;
                float next = Mathf.Clamp(body.center.x + pushSpeed * step,
                    leftEdge + body.width / 2f, rightEdge - body.width / 2f);
                transform.position += Vector3.right * (next - body.center.x);
            }
            if (probeTime > 0f)
            {
                probeTime = Mathf.Max(0f, probeTime - deltaTime);
                if (probeTime <= .13f && !probeResolved)
                {
                    probeResolved = true;
                    var probe = Probes[probeIndex];
                    Rect box = new Rect(transform.position.x + (probeDirection < 0 ? -1.75f : .16f),
                        transform.position.y + probe.Height - .22f, 1.59f, .44f);
                    Rect hurtbox = fighter.Hurtbox;
                    if (fighter.CanBeHit && box.Overlaps(hurtbox))
                        fighter.ReceiveAttack(10, probe.Level, probeDirection, .038f, TrainingImpact.ContactPoint(box, hurtbox));
                    probeIndex = (probeIndex + 1) % Probes.Length;
                }
            }
            flashTime = Mathf.Max(0f, flashTime - deltaTime);
            UpdateAppearance();
        }

        private void UpdateAppearance()
        {
            float flash = flashTime / flashSeconds;
            feedback.intensity = flash;
            Color readyColor = guard == TrainingFighter.Stance.Idle ? baseColor : Color.Lerp(baseColor, TrainingFighter.BlockFlash, .42f);
            artwork.color = Color.Lerp(readyColor, impactColor, flash);
            float crouchOffset = guard == TrainingFighter.Stance.CrouchGuard ? -.43f : 0f;
            float lift = Mathf.Abs(recoil) >= 20f ? .34f * flash : 0f;
            artwork.transform.localPosition = restPosition + new Vector3(0f, crouchOffset + lift, 0f);
            float lean = probeTime > 0f ? (PreparingProbe ? -7f : 14f) * probeDirection : 0f;
            if (IsHeld)
                lean = -4f * heldBy.Facing;
            artwork.transform.localRotation = restRotation * Quaternion.Euler(0f, 0f, lean - recoil * flash);
        }
    }
}
