using UnityEngine;

namespace Webbox.Training
{
    public sealed class TrainingTarget : MonoBehaviour, ITrainingHitTarget
    {
        [SerializeField] private SpriteRenderer artwork;
        [SerializeField] private SpriteRenderer impact;
        [SerializeField, Min(1)] private int maxHealth = 100;
        [SerializeField, Min(0.01f)] private float flashSeconds = 0.15f;
        [SerializeField] private Vector2 hurtOffset = new Vector2(0f, 1.08f);
        [SerializeField] private Vector2 hurtSize = new Vector2(1.02f, 1.98f);

        private Color baseColor;
        private Quaternion restRotation;
        private Vector3 impactScale;
        private float flashTime;
        private float recoil;
        private Color impactColor;
        private Vector3 restPosition;
        private TrainingFighter.Stance guard;
        private int probeIndex;
        private float probeTime;
        private int probeDirection;
        private bool probeResolved;
        private static readonly (FighterSpritePack.AttackLevel Level, float Height, string Name)[] Probes =
        {
            (FighterSpritePack.AttackLevel.Mid, 1.04f, "中段"),
            (FighterSpritePack.AttackLevel.Low, .45f, "下段"),
            (FighterSpritePack.AttackLevel.BreakCrouch, 1.12f, "过顶")
        };

        public int MaxHealth => maxHealth;
        public int Health { get; private set; }
        internal Sprite PreviewSprite => artwork.sprite;
        internal string GuardName => guard switch
        {
            TrainingFighter.Stance.Guard => "站防",
            TrainingFighter.Stance.CrouchGuard => "蹲防",
            _ => "无防"
        };
        internal string ProbeName => Probes[probeIndex].Name;
        internal bool PreparingProbe => probeTime > .13f;
        public bool CanBeThrown => guard != TrainingFighter.Stance.CrouchGuard &&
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
            restRotation = artwork.transform.localRotation;
            impactScale = impact.transform.localScale;
            ResetTarget();
        }

        public void ResetTarget()
        {
            Health = MaxHealth;
            flashTime = 0f;
            recoil = 0f;
            guard = TrainingFighter.Stance.Idle;
            probeIndex = 0;
            probeTime = 0f;
            impact.transform.localScale = impactScale;
            UpdateAppearance();
        }

        public bool ReceiveAttack(int damage, FighterSpritePack.AttackLevel level, int attackDirection)
        {
            bool blocked = TrainingFighter.BlocksAttack(guard, level);
            bool thrown = level == FighterSpritePack.AttackLevel.Throw;
            Health = Mathf.Max(0, Health - (blocked ? damage / 5 : damage));
            flashTime = flashSeconds;
            impactColor = blocked ? TrainingFighter.BlockFlash : new Color(1f, .54f, .33f);
            recoil = attackDirection * (blocked ? 3f : thrown ? 25f : damage >= 17 ? 12f : 5f);
            impact.transform.localScale = impactScale * (damage >= 17 ? 1.2f : 1f);
            impact.flipX = attackDirection < 0;
            if (!blocked)
                probeTime = 0f;
            UpdateAppearance();
            return blocked;
        }

        internal void CycleGuard()
        {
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
            if (probeTime > 0f)
                return;
            probeTime = .55f;
            probeResolved = false;
            probeDirection = fighter.transform.position.x < transform.position.x ? -1 : 1;
        }

        public void Step(float deltaTime, TrainingFighter fighter)
        {
            if (probeTime > 0f)
            {
                probeTime = Mathf.Max(0f, probeTime - deltaTime);
                if (probeTime <= .13f && !probeResolved)
                {
                    probeResolved = true;
                    var probe = Probes[probeIndex];
                    Rect box = new Rect(transform.position.x + (probeDirection < 0 ? -1.75f : .16f),
                        transform.position.y + probe.Height - .22f, 1.59f, .44f);
                    if (!fighter.IsThrown && box.Overlaps(fighter.Hurtbox))
                        fighter.ReceiveAttack(10, probe.Level, probeDirection);
                    probeIndex = (probeIndex + 1) % Probes.Length;
                }
            }
            flashTime = Mathf.Max(0f, flashTime - deltaTime);
            UpdateAppearance();
        }

        private void UpdateAppearance()
        {
            float flash = flashTime / flashSeconds;
            Color readyColor = guard == TrainingFighter.Stance.Idle ? baseColor : Color.Lerp(baseColor, TrainingFighter.BlockFlash, .42f);
            artwork.color = Color.Lerp(readyColor, impactColor, flash);
            float crouchOffset = guard == TrainingFighter.Stance.CrouchGuard ? -.43f : 0f;
            float lift = Mathf.Abs(recoil) >= 20f ? .34f * flash : 0f;
            artwork.transform.localPosition = restPosition + new Vector3(0f, crouchOffset + lift, 0f);
            float lean = probeTime > 0f ? (PreparingProbe ? -7f : 14f) * probeDirection : 0f;
            artwork.transform.localRotation = restRotation * Quaternion.Euler(0f, 0f, lean - recoil * flash);
            impact.enabled = flashTime > 0f;
            impact.color = new Color(1f, 1f, 1f, flash);
        }
    }
}
