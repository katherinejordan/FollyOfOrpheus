using System;
using Unity.VisualScripting;
using UnityEngine;

[Serializable]
public abstract class Enemy : MonoBehaviour, IAttackable
{
    [SerializeField] protected GameObject attackIndicator;
    [SerializeField] protected AttackDirection attackableDirection;

    [Header("Required Attack")]
    [SerializeField] protected bool requireDirection = true;
    [SerializeField] protected bool randomDirection = true;
    [SerializeField, Range(0f, 1f)] protected float stabChance = 0.2f;
    [SerializeField] protected float airHeight = 2.4f;
    [SerializeField] protected LayerMask trackLayer = 1 << 7;

    [Header("Death")]
    [SerializeField] protected float deathDuration = 0.6f;

    [Header("Direction Indicator")]
    [SerializeField] protected Renderer indicatorRenderer;
    [SerializeField] protected Color particleColor = new Color(1f, 0.8f, 0.3f, 0.9f);

    private SlashIndicator particleIndicator;
    public AttackDirection RequiredDirection => attackableDirection;
    public virtual Vector3 AimPoint => transform.position;

    [Header("Speed Gain")]
    [SerializeField] protected float baseSpeedGain;
    [SerializeField] protected float maxDistance;

    [Header("Accuracy (0-1, how centred the hit is)")]
    [SerializeField, Range(0f, 1f)] protected float perfectAccuracy = 0.85f;
    [SerializeField, Range(0f, 1f)] protected float greatAccuracy = 0.65f;
    [SerializeField, Range(0f, 1f)] protected float okayAccuracy = 0.45f;

    private Animator animator;

    public SoundData deathsound;

    private void Awake()
    {
        animator = GetComponent<Animator>();

        if (randomDirection)
        {
            attackableDirection = IsInAir() ? AttackDirection.VERTICAL : RandomDirection();
            // The authored marker would now show the wrong direction.
            if (attackIndicator != null) attackIndicator.SetActive(false);
        }
        SetupIndicator();
    }

    private AttackDirection RandomDirection()
    {
        if (UnityEngine.Random.value < stabChance) return AttackDirection.DIRECT;
        return (AttackDirection)UnityEngine.Random.Range((int)AttackDirection.HORIZONTAL, (int)AttackDirection.DIAGONAL_DOWN_RIGHT + 1);
    }

    private bool IsInAir()
    {
        Renderer body = GetComponentInChildren<Renderer>();
        Vector3 from = body != null ? body.bounds.center : transform.position;
        if (Physics.Raycast(from, Vector3.down, out RaycastHit hit, 50f, trackLayer, QueryTriggerInteraction.Ignore))
            return from.y - hit.point.y > airHeight;
        return false;
    }

    private void SetupIndicator()
    {
        Renderer target = indicatorRenderer != null ? indicatorRenderer : FindBodyRenderer();
        if (target == null) return;
        particleIndicator = SlashIndicator.Create(transform, target, Vector2FromAttackDirection(attackableDirection), particleColor);
    }

    private Renderer FindBodyRenderer()
    {
        Renderer firstMesh = null;
        foreach (Renderer candidate in GetComponentsInChildren<Renderer>(true))
        {
            if (candidate.name.IndexOf("Body", StringComparison.OrdinalIgnoreCase) >= 0) return candidate;
            if (firstMesh == null && (candidate is SkinnedMeshRenderer || candidate is MeshRenderer)) firstMesh = candidate;
        }
        return firstMesh;
    }

    private IBoostable player;
    public void Attack(Vector2 dir, Vector3 pos, IBoostable boostable)
    {

        AttackDirection aDir = AttackDirectionFromVector2(dir);
        if (requireDirection && aDir != attackableDirection) return;

        player = boostable;
        AttackInternal(aDir, pos);
    }

    protected virtual void AttackInternal(AttackDirection dir, Vector3 pos)
    {
        float accuracy = GetAccuracy(pos);
        if (accuracy == 0) return;

        Boost(accuracy);
        Die();
    }

    protected abstract float GetAccuracy(Vector3 pos);
    protected void Boost(float accuracy)
    {
        if (player == null) return;
        AccuracyLevel level = LevelFor(accuracy);
        player.Boost(baseSpeedGain * SpeedGainMultiplier(level), level);
    }

    private AccuracyLevel LevelFor(float accuracy)
    {
        if (accuracy >= perfectAccuracy) return AccuracyLevel.PERFECT;
        if (accuracy >= greatAccuracy) return AccuracyLevel.GREAT;
        if (accuracy >= okayAccuracy) return AccuracyLevel.OKAY;
        return AccuracyLevel.POOR;
    }

    private static float SpeedGainMultiplier(AccuracyLevel level)
    {
        switch (level)
        {
            case AccuracyLevel.PERFECT: return 1f;
            case AccuracyLevel.GREAT: return 0.75f;
            case AccuracyLevel.OKAY: return 0.5f;
            default: return 0.25f;
        }
    }

    protected virtual void Die()
    {
        animator.SetBool("Dying", true);
        if (particleIndicator != null) particleIndicator.Burst();
        AudioManager.Instance?.Play(deathsound);
        // Stays around for the death animation, so stop it being hit again meanwhile.
        foreach (Collider c in GetComponentsInChildren<Collider>()) c.enabled = false;
        Destroy(gameObject, deathDuration);
    }

    public static AttackDirection AttackDirectionFromVector2(Vector2 vector)
    {
        float x = vector.x;
        float y = vector.y;

        if ((x > 0 && y > 0) || (x < 0 && y < 0)) return AttackDirection.DIAGONAL_UP_RIGHT;
        if ((x > 0 && y < 0) || (x < 0 && y > 0)) return AttackDirection.DIAGONAL_DOWN_RIGHT;
        if (x != 0 && y == 0) return AttackDirection.HORIZONTAL;
        if (x == 0 && y != 0) return AttackDirection.VERTICAL;
        return AttackDirection.DIRECT;
    }

    public static Vector2 Vector2FromAttackDirection(AttackDirection direction)
    {
        switch (direction)
        {
            case AttackDirection.HORIZONTAL:
                return Vector2.right;
            case AttackDirection.VERTICAL:
                return Vector2.up;
            case AttackDirection.DIAGONAL_UP_RIGHT:
                return Vector2.right + Vector2.up;
            case AttackDirection.DIAGONAL_DOWN_RIGHT:
                return Vector2.right + Vector2.down;
            default:
                return Vector2.zero;
        }
    }
}