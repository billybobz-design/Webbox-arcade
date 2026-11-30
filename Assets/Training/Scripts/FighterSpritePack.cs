using System;
using UnityEngine;

namespace Webbox.Training
{
    [CreateAssetMenu(menuName = "Webbox/Fighter Sprite Pack", fileName = "FighterSpritePack")]
    public sealed class FighterSpritePack : ScriptableObject
    {
        [SerializeField] private string displayName;
        [SerializeField] private Sprite portrait;
        [SerializeField, TextArea(1, 3)] private string biography;
        [SerializeField, Tooltip("Vertical hitbox adjustments in world units. X: light, Y: hook, Z: heavy.")]
        private Vector3 hitHeightOffsets;

        [Header("Stances · face right, pivot at feet")]
        [SerializeField] private Sprite[] idleFrames;
        [SerializeField] private Sprite[] walkFrames;
        [SerializeField] private Sprite[] guardFrames;
        [SerializeField] private Sprite[] crouchFrames;
        [SerializeField] private Sprite[] jumpFrames;
        [SerializeField] private Sprite[] landFrames;
        [SerializeField] private Sprite airShadow;

        [Header("Light punch")]
        [SerializeField] private Sprite[] windupFrames;
        [SerializeField] private Sprite[] activeFrames;
        [SerializeField] private Sprite[] recoveryFrames;

        [Header("Hook")]
        [SerializeField] private Sprite[] hookWindupFrames;
        [SerializeField] private Sprite[] hookActiveFrames;
        [SerializeField] private Sprite[] hookRecoveryFrames;

        [Header("Heavy punch")]
        [SerializeField] private Sprite[] heavyWindupFrames;
        [SerializeField] private Sprite[] heavyActiveFrames;
        [SerializeField] private Sprite[] heavyRecoveryFrames;

        public enum AttackLevel { High, Mid, Low, BreakCrouch, Throw }

        [Serializable]
        internal struct Move
        {
            public AttackLevel level;
            [Min(0.01f)] public float windup;
            [Min(0.01f)] public float active;
            [Min(0.01f)] public float recovery;
            [Min(1)] public int damage;
            [Min(0f)] public float hitStop;
            public Vector2 offset;
            public Vector2 size;
            public Sprite[] windupFrames;
            public Sprite[] activeFrames;
            public Sprite[] recoveryFrames;

            public Move(AttackLevel level, float windup, float active, float recovery, int damage,
                float x, float y, float width, float height, float hitStop = 0.035f)
            {
                this.level = level;
                this.windup = windup;
                this.active = active;
                this.recovery = recovery;
                this.damage = damage;
                this.hitStop = hitStop;
                offset = new Vector2(x, y);
                size = new Vector2(width, height);
                windupFrames = activeFrames = recoveryFrames = null;
            }
        }

        [Header("Arcade move set")]
        [SerializeField] private Sprite[] crouchGuardFrames;
        [SerializeField, Min(0.05f)] private float signatureWindow = 0.45f;
        [SerializeField] private Move lowPunch = new(AttackLevel.Mid, .08f, .12f, .15f, 10, 1.04f, 1.55f, .88f, .46f);
        [SerializeField] private Move highPunch = new(AttackLevel.High, .13f, .10f, .20f, 17, 1.13f, 1.67f, .87f, .57f);
        [SerializeField] private Move lowKick = new(AttackLevel.Low, .10f, .10f, .21f, 12, 1.16f, .55f, .94f, .40f);
        [SerializeField] private Move highKick = new(AttackLevel.High, .14f, .10f, .23f, 18, 1.24f, 1.43f, 1.01f, .52f);
        [SerializeField] private Move crouchPunch = new(AttackLevel.Mid, .08f, .10f, .17f, 9, .92f, .92f, .77f, .42f);
        [SerializeField] private Move uppercut = new(AttackLevel.High, .12f, .09f, .27f, 22, .87f, 1.63f, .68f, 1.05f);
        [SerializeField] private Move sweep = new(AttackLevel.Low, .14f, .11f, .26f, 16, 1.22f, .29f, 1.08f, .45f);
        [SerializeField] private Move roundhouse = new(AttackLevel.BreakCrouch, .16f, .10f, .26f, 21, 1.20f, 1.40f, 1.06f, .66f);
        [SerializeField] private Move jumpPunch = new(AttackLevel.High, .06f, .13f, .14f, 12, .96f, 1.04f, .81f, .66f);
        [SerializeField] private Move jumpKick = new(AttackLevel.BreakCrouch, .07f, .14f, .16f, 16, 1.18f, .75f, 1.03f, .66f);
        [SerializeField] private Move signature = new(AttackLevel.Mid, .14f, .15f, .24f, 25, 1.35f, 1.33f, 1.22f, .75f, .075f);
        [SerializeField] private Move crouchLowKick = new(AttackLevel.Low, .16f, .10f, .22f, 11, 1.12f, .32f, 1.02f, .39f);
        [SerializeField] private Move crouchHighKick = new(AttackLevel.Mid, .19f, .10f, .25f, 14, 1.05f, 1.18f, .99f, .56f);
        [SerializeField] private Move closeThrow = new(AttackLevel.Throw, .11f, .09f, .29f, 18, .45f, 1.2f, .9f, 1f, .045f);
        [SerializeField] private Sprite throwReaction;

        internal float SignatureWindow => signatureWindow;

        internal Move GetMove(TrainingFighter.PunchKind kind) => kind switch
        {
            TrainingFighter.PunchKind.HighPunch => highPunch,
            TrainingFighter.PunchKind.LowKick => lowKick,
            TrainingFighter.PunchKind.HighKick => highKick,
            TrainingFighter.PunchKind.CrouchPunch => crouchPunch,
            TrainingFighter.PunchKind.Uppercut => uppercut,
            TrainingFighter.PunchKind.Sweep => sweep,
            TrainingFighter.PunchKind.Roundhouse => roundhouse,
            TrainingFighter.PunchKind.JumpPunch => jumpPunch,
            TrainingFighter.PunchKind.JumpKick => jumpKick,
            TrainingFighter.PunchKind.Signature => signature,
            TrainingFighter.PunchKind.CrouchLowKick => crouchLowKick,
            TrainingFighter.PunchKind.CrouchHighKick => crouchHighKick,
            TrainingFighter.PunchKind.Throw => closeThrow,
            _ => lowPunch
        };

        internal Sprite IdlePose => idleFrames != null && idleFrames.Length > 0 ? idleFrames[0] : null;
        internal Sprite AirShadow => airShadow;
        internal Sprite ThrowReaction => throwReaction;
        internal bool HasThrow => closeThrow.activeFrames?.Length > 0;
        internal bool HasCrouchLowKick => crouchLowKick.activeFrames?.Length > 0;
        internal bool HasCrouchHighKick => crouchHighKick.activeFrames?.Length > 0;
        internal string DisplayName => string.IsNullOrWhiteSpace(displayName) ? name : displayName;
        internal Sprite Portrait => portrait;
        internal string Biography => biography;

        internal float GetHitHeightOffset(TrainingFighter.PunchKind kind) => kind switch
        {
            TrainingFighter.PunchKind.LowPunch => hitHeightOffsets.x,
            TrainingFighter.PunchKind.Uppercut => hitHeightOffsets.y,
            TrainingFighter.PunchKind.HighPunch => hitHeightOffsets.z,
            _ => 0f
        };

        internal Sprite[] GetStanceFrames(TrainingFighter.Stance stance) => stance switch
        {
            TrainingFighter.Stance.Walk => walkFrames,
            TrainingFighter.Stance.Guard => guardFrames,
            TrainingFighter.Stance.CrouchGuard => crouchGuardFrames?.Length > 0 ? crouchGuardFrames : crouchFrames,
            TrainingFighter.Stance.Crouch => crouchFrames,
            TrainingFighter.Stance.Jump => jumpFrames,
            TrainingFighter.Stance.Land => landFrames,
            _ => idleFrames
        };

        internal Sprite[] GetPunchFrames(TrainingFighter.PunchKind kind, TrainingFighter.PunchPhase phase)
        {
            Move move = GetMove(kind);
            Sprite[] custom = phase switch
            {
                TrainingFighter.PunchPhase.Windup => move.windupFrames,
                TrainingFighter.PunchPhase.Active => move.activeFrames,
                _ => move.recoveryFrames
            };
            if (custom?.Length > 0)
                return custom;

            var frames = (kind, phase) switch
            {
                (TrainingFighter.PunchKind.Uppercut, TrainingFighter.PunchPhase.Windup) => hookWindupFrames,
                (TrainingFighter.PunchKind.Uppercut, TrainingFighter.PunchPhase.Active) => hookActiveFrames,
                (TrainingFighter.PunchKind.Uppercut, TrainingFighter.PunchPhase.Recovery) => hookRecoveryFrames,
                (TrainingFighter.PunchKind.HighPunch, TrainingFighter.PunchPhase.Windup) => heavyWindupFrames,
                (TrainingFighter.PunchKind.HighPunch, TrainingFighter.PunchPhase.Active) => heavyActiveFrames,
                (TrainingFighter.PunchKind.HighPunch, TrainingFighter.PunchPhase.Recovery) => heavyRecoveryFrames,
                _ => null
            };
            if (frames != null && frames.Length > 0)
                return frames;

            return phase switch
            {
                TrainingFighter.PunchPhase.Windup => windupFrames,
                TrainingFighter.PunchPhase.Active => activeFrames,
                _ => recoveryFrames
            };
        }
    }
}
