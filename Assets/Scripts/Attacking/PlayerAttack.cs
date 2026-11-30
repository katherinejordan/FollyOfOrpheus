using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerController))]
public class PlayerAttack : MonoBehaviour, IBoostable
{
    [SerializeField] InputReader reader;
    [SerializeField] BoxCollider hitbox;
    [SerializeField] LayerMask enemyLayer;
    [SerializeField] float windowLength = 0.25f;
    [SerializeField] float missPenalty = 5;
    [SerializeField] float cooldown = 0.5f;

    [Header("Hit Range")]
    [Tooltip("Hits reach this many seconds ahead at your current speed, so enemies die in front of you where you can see it.")]
    [SerializeField] float reachTime = 0.8f;
    [Tooltip("Extra sideways reach (units) on each side. An enemy's centre must be within the hitbox width plus this.")]
    [SerializeField] float extraWidth = 0.75f;
    [Tooltip("Extra height (units) added to the top of the hitbox, for enemies above you.")]
    [SerializeField] float extraHeight = 3.5f;

    [Header("Drawn stroke (mouse)")]
    [Tooltip("Shortest stroke (as a fraction of screen height) that counts as a slash. Shorter = stab.")]
    [SerializeField, Range(0.005f, 0.2f)] float strokeThreshold = 0.04f;
    [Tooltip("Ignore cursor movement smaller than this (pixels) when recording the stroke.")]
    [SerializeField] float strokeSampleSpacing = 4f;

    [Header("Attack Circle (stroke display)")]
    [Tooltip("Circle centre in viewport coords (0-1).")]
    [SerializeField] Vector2 circleAnchor = new Vector2(0.5f, 0.62f);
    [Tooltip("Circle radius as a fraction of screen height.")]
    [SerializeField] float circleRadius = 0.16f;
    [SerializeField] Color circleRingColor = new Color(1f, 0.82f, 0.35f, 0.25f);
    [SerializeField] Color sparkColor = new Color(1f, 0.82f, 0.35f, 1f);
    [SerializeField] float sparkLifetime = 0.4f;
    [SerializeField] Vector2 sparkSize = new Vector2(14f, 26f);
    [Tooltip("Pixels between sparks.")]
    [SerializeField] float sparkSpacing = 7f;

    [Header("Accuracy Feedback (particle effects)")]
    [SerializeField] GameObject perfectFeedback;
    [SerializeField] GameObject greatFeedback;
    [SerializeField] GameObject okayFeedback;
    [SerializeField] GameObject poorFeedback;
    [SerializeField] GameObject missFeedback;

    [Header("Flick (gamepad right stick)")]
    [SerializeField, Range(0f, 1f)] float flickThreshold = 0.8f;
    [Tooltip("The stick must come back inside this before another flick counts.")]
    [SerializeField, Range(0f, 1f)] float flickRearm = 0.35f;

    [Header("Feel")]
    [Tooltip("An attack made this long before the cooldown ends is queued instead of dropped.")]
    [SerializeField] float inputBuffer = 0.15f;

    public event UnityAction<Vector2> AttackPerformed = delegate { };

    private bool attackHit;
    private bool isAttacking;
    private PlayerController controller;

    private bool strokeActive;
    private Vector2 strokeOffset;
    private readonly List<Vector2> strokePoints = new List<Vector2>();
    private CursorSparks sparks;
    private GameObject lastFeedback;
    private Vector3 lastHitPoint;
    private bool stickArmed = true;

    private bool hasBuffered;
    private Vector2 bufferedDir;
    private float bufferedAt;

    private static readonly Vector2 Stab = Vector2.zero;

    private void Awake()
    {
        controller = GetComponent<PlayerController>();
    }

    private void OnEnable()
    {
        reader.AttackPressed += OnAttackPressed;
        reader.AttackReleased += OnAttackReleased;
    }

    private void OnDisable()
    {
        reader.AttackPressed -= OnAttackPressed;
        reader.AttackReleased -= OnAttackReleased;
        strokeActive = false;
        hasBuffered = false;
        if (sparks != null) sparks.End(false);
    }

    private InputAction LookAction => reader.inputActions?.Player.Look;
    private InputAction AttackAction => reader.inputActions?.Player.Attack;
    private float StrokeThresholdPixels => strokeThreshold * Screen.height;

    private static bool IsPad(InputControl control) =>
        control != null && (control.device is Gamepad || control.device is Joystick);

    private void OnAttackPressed()
    {
        if (Time.timeScale <= 0f) return;

        bool pressedWithMouse = AttackAction?.activeControl?.device is Pointer;
        if (pressedWithMouse) BeginStroke();
        else RequestAttack(Stab);
    }

    private void OnAttackReleased()
    {
        if (!strokeActive) return;
        strokeActive = false;
        ReadStrokeMovement();

        Sparks.End(flash: true);
        RequestAttack(ClassifyStroke(strokePoints, StrokeThresholdPixels));
    }

    private void Update()
    {
        if (Time.timeScale <= 0f) return;

        if (strokeActive) ReadStrokeMovement();
        HandleStickFlick();
        ReleaseBufferedAttack();
    }

    private void HandleStickFlick()
    {
        InputAction look = LookAction;
        if (look == null || !IsPad(look.activeControl)) return;

        Vector2 stick = look.ReadValue<Vector2>();
        float tilt = stick.magnitude;
        if (stickArmed && tilt >= flickThreshold)
        {
            stickArmed = false;
            RequestAttack(Snap(stick));
        }
        else if (tilt <= flickRearm)
        {
            stickArmed = true;
        }
    }

    private void ReleaseBufferedAttack()
    {
        if (!hasBuffered || isAttacking) return;
        hasBuffered = false;
        if (Time.time - bufferedAt <= inputBuffer) StartAttack(bufferedDir);
    }

    private CursorSparks Sparks
    {
        get
        {
            if (sparks == null)
            {
                var go = new GameObject("CursorSparks");
                go.transform.SetParent(transform, false);
                sparks = go.AddComponent<CursorSparks>();
            }
            sparks.anchorViewport = circleAnchor;
            sparks.radiusFractionOfHeight = circleRadius;
            sparks.ringColor = circleRingColor;
            sparks.color = sparkColor;
            sparks.lifetime = sparkLifetime;
            sparks.sizeRangePixels = sparkSize;
            sparks.spacingPixels = sparkSpacing;
            return sparks;
        }
    }

    private void BeginStroke()
    {
        strokeActive = true;
        strokeOffset = Vector2.zero;
        strokePoints.Clear();
        strokePoints.Add(strokeOffset);
        Sparks.Begin();
    }

    // The cursor is locked during play, so strokes come from mouse movement rather than position.
    private void ReadStrokeMovement()
    {
        InputAction look = LookAction;
        if (look == null || IsPad(look.activeControl)) return;
        Vector2 mouseDelta = look.ReadValue<Vector2>();
        if (mouseDelta == Vector2.zero) return;
        strokeOffset += mouseDelta;
        AddStrokePoint(strokeOffset);
        Sparks.Trace(strokeOffset);
    }

    // Evenly spaced samples, so slow parts of the stroke don't outweigh fast ones in the fit.
    private void AddStrokePoint(Vector2 point)
    {
        if (strokePoints.Count == 0 || (point - strokePoints[strokePoints.Count - 1]).magnitude >= strokeSampleSpacing)
            strokePoints.Add(point);
    }

    public static Vector2 ClassifyStroke(IReadOnlyList<Vector2> points, float minLength)
    {
        if (points == null || points.Count < 2) return Stab;

        Vector2 mean = Mean(points);
        (float varianceX, float varianceY, float covarianceXY) = Covariance(points, mean);
        Vector2 bestFitAxis = PrincipalAxis(varianceX, varianceY, covarianceXY);
        if (ExtentAlong(points, mean, bestFitAxis) < minLength) return Stab;

        bool drawnBackwards = Vector2.Dot(points[points.Count - 1] - points[0], bestFitAxis) < 0f;
        if (drawnBackwards) bestFitAxis = -bestFitAxis;
        return Snap(bestFitAxis);
    }

    private static Vector2 Mean(IReadOnlyList<Vector2> points)
    {
        Vector2 sum = Vector2.zero;
        foreach (Vector2 point in points) sum += point;
        return sum / points.Count;
    }

    private static (float, float, float) Covariance(IReadOnlyList<Vector2> points, Vector2 mean)
    {
        float varianceX = 0f, varianceY = 0f, covarianceXY = 0f;
        foreach (Vector2 point in points)
        {
            Vector2 fromMean = point - mean;
            varianceX += fromMean.x * fromMean.x;
            varianceY += fromMean.y * fromMean.y;
            covarianceXY += fromMean.x * fromMean.y;
        }
        return (varianceX, varianceY, covarianceXY);
    }

    private static Vector2 PrincipalAxis(float varianceX, float varianceY, float covarianceXY)
    {
        float angle = 0.5f * Mathf.Atan2(2f * covarianceXY, varianceX - varianceY);
        return new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
    }

    private static float ExtentAlong(IReadOnlyList<Vector2> points, Vector2 mean, Vector2 axis)
    {
        float min = float.MaxValue, max = float.MinValue;
        foreach (Vector2 point in points)
        {
            float along = Vector2.Dot(point - mean, axis);
            min = Mathf.Min(min, along);
            max = Mathf.Max(max, along);
        }
        return max - min;
    }

    public static Vector2 Snap(Vector2 direction)
    {
        if (direction.sqrMagnitude < 0.0001f) return Stab;
        float angle = Mathf.Atan2(direction.y, direction.x);
        float step = Mathf.PI / 4f;
        float snapped = Mathf.Round(angle / step) * step;
        return new Vector2(Mathf.Round(Mathf.Cos(snapped)), Mathf.Round(Mathf.Sin(snapped)));
    }

    private void RequestAttack(Vector2 dir)
    {
        if (!enabled || !controller.enabled) return;
        if (!isAttacking)
        {
            StartAttack(dir);
            return;
        }
        hasBuffered = true;
        bufferedDir = dir;
        bufferedAt = Time.time;
    }

    private void StartAttack(Vector2 dir)
    {
        StartCoroutine(AttackRoutine(dir));
    }

    public void Boost(float boostAmount, AccuracyLevel level)
    {
        attackHit = true;
        controller.Boost(boostAmount, level);
        ShowFeedback(FeedbackFor(level), InFrontOfEnemy(lastHitPoint), null);
    }

    private GameObject FeedbackFor(AccuracyLevel level)
    {
        switch (level)
        {
            case AccuracyLevel.PERFECT: return perfectFeedback;
            case AccuracyLevel.GREAT: return greatFeedback;
            case AccuracyLevel.OKAY: return okayFeedback;
            default: return poorFeedback;
        }
    }

    private void ShowFeedback(GameObject feedbackPrefab, Vector3 position, Transform followTarget)
    {
        if (feedbackPrefab == null) return;
        lastFeedback = Instantiate(feedbackPrefab, position, Quaternion.identity, followTarget);
    }

    // Bursts start inside the enemy's body otherwise, hidden until they fly clear of it.
    private static Vector3 InFrontOfEnemy(Vector3 enemyCenter)
    {
        Camera view = Camera.main;
        if (view == null) return enemyCenter;
        return enemyCenter + (view.transform.position - enemyCenter).normalized * 1.2f;
    }

    // Just ahead of the player and attached to them, so a miss doesn't get left behind at speed.
    private void ShowMissFeedback()
    {
        Quaternion rotation = controller.SlopeRotation;
        Vector3 inFront = hitbox.transform.TransformPoint(hitbox.center) + rotation * new Vector3(0f, 0.5f, 4f);
        ShowFeedback(missFeedback, inFront, transform);
    }

    private IEnumerator AttackRoutine(Vector2 dir)
    {
        controller.AttackBurst(dir);
        isAttacking = true;
        attackHit = false;
        AttackPerformed.Invoke(dir);

        float timer = 0f;
        while (timer < windowLength)
        {
            HitEnemiesInReach(dir);
            if (attackHit) break;
            timer += Time.fixedDeltaTime;
            yield return new WaitForFixedUpdate();
        }

        if (!attackHit)
        {
            controller.Slow(missPenalty);
            ShowMissFeedback();
        }
        yield return new WaitForSeconds(cooldown);
        isAttacking = false;
    }

    private void HitEnemiesInReach(Vector2 dir)
    {
        // Aligned to the track slope, not the body lean, so the long reach doesn't swing sideways or dip into hills.
        Quaternion rotation = controller.SlopeRotation;
        Vector3 forward = rotation * Vector3.forward, right = rotation * Vector3.right, up = rotation * Vector3.up;

        Vector3 hitboxCenter = hitbox.transform.TransformPoint(hitbox.center);
        Vector3 hitboxHalfSize = Vector3.Scale(hitbox.size, hitbox.transform.lossyScale) * 0.5f;
        float reach = controller.Speed * reachTime;
        Vector3 reachCenter = hitboxCenter + forward * (reach * 0.5f) + up * (extraHeight * 0.5f);
        Vector3 reachHalfSize = hitboxHalfSize + new Vector3(extraWidth, extraHeight * 0.5f, reach * 0.5f);

        float sidewaysReach = hitboxHalfSize.x + extraWidth;

        foreach (Collider enemyCollider in Physics.OverlapBox(reachCenter, reachHalfSize, rotation, enemyLayer))
        {
            if (enemyCollider.TryGetComponent(out IAttackable attackable))
            {
                // Big enemy colliders overlap from far to the side; require the enemy's centre to be in reach.
                float sidewaysOffset = Mathf.Abs(Vector3.Dot(attackable.AimPoint - hitboxCenter, right));
                if (sidewaysOffset > sidewaysReach) continue;

                Vector3 accuracyPoint = AccuracyPoint(attackable.AimPoint, hitboxCenter, hitboxHalfSize.y, forward, right, up);
                lastHitPoint = attackable.AimPoint;
                attackable.Attack(dir, accuracyPoint, this);
            }
        }
    }

    // Only lining up sideways counts toward accuracy: the player can't aim up or down, so any height
    // the reach box covers is forgiven.
    private Vector3 AccuracyPoint(Vector3 enemyCenter, Vector3 hitboxCenter, float hitboxHalfHeight, Vector3 forward, Vector3 right, Vector3 up)
    {
        Vector3 hitboxAxisAtEnemy = hitboxCenter + forward * Vector3.Dot(enemyCenter - hitboxCenter, forward);
        Vector3 offset = enemyCenter - hitboxAxisAtEnemy;
        float upward = Vector3.Dot(offset, up);
        float upwardCovered = Mathf.Clamp(upward, -hitboxHalfHeight, hitboxHalfHeight + extraHeight);
        return hitboxAxisAtEnemy + up * upwardCovered;
    }
}
