using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Animator), typeof(Rigidbody))]
public class PlayerController : MonoBehaviour, IBoostable
{
    [Header("Player Prefs")]
    [SerializeField] private float speed = 10f;
    [SerializeField] private float maxSpeed = 150;
    [SerializeField] private float minSpeed = 7;
    [SerializeField] private float sideBurst = 5;
    [SerializeField] private float forwardBurst = 5;
    [SerializeField] private float burstVertical = 5;
    [SerializeField] private float burstFade = 20;

    [SerializeField] private float decayRate;

    [Header("Start Ramp")]
    [Tooltip("Seconds to reach full speed at the start of a run.")]
    [SerializeField] private float rampTime = 3f;
    [Tooltip("How fast you start, as a fraction of full speed (0.2 = 20%).")]
    [SerializeField, Range(0f, 1f)] private float rampStartPercent = 0.2f;

    [Header("Steering (A/D, left stick)")]
    [Tooltip("Top sideways speed (units/sec) at min run speed.")]
    [SerializeField] private float maxStrafeSpeed = 16f;
    [Tooltip("Extra sideways speed for every unit of forward speed, so dodging keeps up when you're fast.")]
    [SerializeField] private float strafeSpeedPerForward = 0.1f;
    [Tooltip("How fast you reach strafe speed when you press a direction (units/sec^2).")]
    [SerializeField] private float strafeAcceleration = 140f;
    [Tooltip("How fast you stop or reverse when you let go / press the other way. Higher than acceleration = crisp stops.")]
    [SerializeField] private float strafeDeceleration = 220f;

    [Header("Lean (visual only)")]
    [Tooltip("Max yaw (degrees) the body turns toward the way it's moving.")]
    [SerializeField] private float maxLeanAngle = 15f;
    [Tooltip("How quickly the lean follows movement.")]
    [SerializeField] private float leanSmoothing = 10f;

    [Header("Obstacles")]
    [Tooltip("Sideways push (units/sec) when running square into an obstacle, toward its nearer edge.")]
    [SerializeField] private float deflectSpeed = 18f;
    [Tooltip("Surfaces facing you at least this much (0 = side-on, 1 = square-on) count as obstacles to slide off.")]
    [SerializeField, Range(0f, 1f)] private float deflectMinFacing = 0.2f;
    [Tooltip("Half the track width from where the run starts. Near an edge, obstacles push you back toward the middle.")]
    [SerializeField] private float trackHalfWidth = 9.5f;
    [Tooltip("If pushing sideways around an obstacle makes no progress for this long, try the other side.")]
    [SerializeField] private float deflectFlipTime = 0.3f;
    [Tooltip("How far ahead (units) to look for an opening around an obstacle.")]
    [SerializeField] private float openingLookAhead = 4f;

    [Header("Camera")]
    [Tooltip("Cinemachine tracking target. Kept facing straight down the track so leaning never swings the camera.")]
    [SerializeField] private Transform cameraTarget;

    [Header("Ground Check")]
    [SerializeField] private LayerMask groundLayer;
    [SerializeField] private float distanceFromGround = 0.15f;

    [Header("Input")]
    [SerializeField] private InputReader reader;
    private Rigidbody rb;
    private Animator animator;
    private Collider col;
    private float startAngle;
    private Vector3 trackForward;
    private Vector3 trackRight;
    private Quaternion trackRotation;
    private float steerInput;
    private float lateralVelocity;
    private float lastCommandedLateralSpeed;
    private Vector3 cameraTargetLocalPos;
    private float trackCenterLateral;

    private bool obstacleContact;
    private Vector3 obstacleNormalSum;
    private float obstacleCenterLateral;
    private float escapeSide;
    private float escapeBlockedTimer;
    private int escapeFlips;
    private float noObstacleTimer;
    private float retreatTimer;
    private float lean;
    private Vector3 velocity;
    private Vector3 burstVelocity;
    private float rampTimer;
    public float Speed => speed * RampFactor;
    public float MinSpeed => minSpeed;
    public Quaternion TrackRotation => trackRotation;
    public Quaternion SlopeRotation
    {
        get
        {
            if (col != null && Physics.Raycast(col.bounds.center, Vector3.down, out RaycastHit hit, GroundRayLength + 2f, groundLayer))
            {
                Vector3 forwardAlongSlope = Vector3.ProjectOnPlane(trackForward, hit.normal);
                if (forwardAlongSlope.sqrMagnitude > 0.0001f) return Quaternion.LookRotation(forwardAlongSlope.normalized, hit.normal);
            }
            return trackRotation;
        }
    }
    public float MaxSpeed => maxSpeed;
    private float RampFactor => Mathf.SmoothStep(rampStartPercent, 1f, rampTimer / Mathf.Max(rampTime, 0.01f));

    [Header("Bad Practice BUT I DONT GIVE A GAF")]
    public SoundData attackSound1;
    public SoundData attackSound2;
    public SoundData down;
    public SoundData up;
    public SoundData run;
    private AudioSource runSource;
    public void PlaySound(SoundData sound)
    {
        AudioManager.Instance?.Play(sound);
    }

    private void StopRun()
    {
        if (runSource == null) return;
        runSource.Stop();
        runSource = null;
    }


    private void OnEnable()
    {
        rampTimer = 0f;
        rb = GetComponent<Rigidbody>();

        startAngle = transform.eulerAngles.y;
        trackRotation = Quaternion.Euler(0f, startAngle, 0f);
        trackForward = trackRotation * Vector3.forward;
        trackRight = trackRotation * Vector3.right;
        steerInput = 0f;
        if (cameraTarget != null) cameraTargetLocalPos = cameraTarget.localPosition;
        lateralVelocity = 0f;
        lastCommandedLateralSpeed = 0f;
        escapeSide = 0f;
        trackCenterLateral = Vector3.Dot(rb.position, trackRight);
        lean = 0f;
        animator = GetComponent<Animator>();
        col = GetComponentInChildren<Collider>();
        EnsureFrictionlessCollider();

        Cursor.lockState = CursorLockMode.Locked;
        animator.SetBool("IsRunning", true);
    }

    private void Update()
    {
        ReadSteering();

        animator.SetFloat("Speed", speed / maxSpeed);

        run.pitchRange = new Vector2(.45f + 2 * speed/maxSpeed, .5f + 2 *speed/maxSpeed);

        if (IsGrounded() && Time.timeScale > 0f)
        {
            if (runSource == null || !runSource.isPlaying)
                runSource = AudioManager.Instance?.Play(run);
        }
        else
        {
            StopRun();
        }
    }

    private void OnDisable()
    {
        StopRun();
    }

    public bool IsRamping()
    {
        return rampTimer < rampTime;
    }

    private void ReadSteering()
    {
        steerInput = Time.timeScale > 0f && reader != null ? Mathf.Clamp(reader.MoveInput.x, -1f, 1f) : 0f;
    }

    // Movement sets velocity directly, so friction isn't needed, and it would pin the player against obstacles.
    private void EnsureFrictionlessCollider()
    {
        if (col == null || col.sharedMaterial != null) return;
        col.sharedMaterial = new PhysicsMaterial("PlayerNoFriction")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounciness = 0f,
            bounceCombine = PhysicsMaterialCombine.Minimum,
        };
    }

    private void LateUpdate()
    {
        if (cameraTarget == null) return;
        // The body leans while strafing; the camera target ignores that so the camera doesn't swing.
        cameraTarget.SetPositionAndRotation(transform.position + trackRotation * cameraTargetLocalPos, trackRotation);
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        UpdateRampAndDecay(dt);

        float forwardSpeed = speed * RampFactor;
        float strafeCap = maxStrafeSpeed + forwardSpeed * strafeSpeedPerForward;
        float actualLateralSpeed = Vector3.Dot(rb.linearVelocity, trackRight);

        UpdateSteering(strafeCap, actualLateralSpeed, dt);
        UpdateObstacleEscape(strafeCap, forwardSpeed, actualLateralSpeed, dt);
        ApplyVelocity(forwardSpeed, dt);
        UpdateLean(strafeCap, dt);
    }

    private void UpdateRampAndDecay(float dt)
    {
        rampTimer += dt;
        if (!IsRamping())
        {
            speed = Mathf.Max(speed - decayRate * dt, minSpeed);
        }
    }

    private void UpdateSteering(float strafeCap, float actualLateralSpeed, float dt)
    {
        // A wall stopped us, so drop the built-up speed and let reversing respond instantly.
        if (WasStoppedSidewaysLastStep(actualLateralSpeed)) lateralVelocity = 0f;

        float targetLateral = steerInput * strafeCap;
        bool speedingUp = Mathf.Abs(targetLateral) > Mathf.Abs(lateralVelocity) && Mathf.Sign(targetLateral) == Mathf.Sign(lateralVelocity);
        bool fromRest = Mathf.Approximately(lateralVelocity, 0f);
        float rate = speedingUp || fromRest ? strafeAcceleration : strafeDeceleration;
        lateralVelocity = Mathf.MoveTowards(lateralVelocity, targetLateral, rate * dt);
    }

    private bool WasStoppedSidewaysLastStep(float actualLateralSpeed)
    {
        return Mathf.Abs(lastCommandedLateralSpeed) > 1f && Mathf.Abs(actualLateralSpeed) < Mathf.Abs(lastCommandedLateralSpeed) * 0.25f;
    }

    private void UpdateObstacleEscape(float strafeCap, float forwardSpeed, float actualLateralSpeed, float dt)
    {
        if (obstacleContact)
        {
            noObstacleTimer = 0f;
            SlideOffObstacle(strafeCap, forwardSpeed, actualLateralSpeed, dt);
        }
        else if ((noObstacleTimer += dt) > 0.25f)
        {
            ResetEscape();
        }
    }

    private void ResetEscape()
    {
        escapeSide = 0f;
        escapeBlockedTimer = 0f;
        escapeFlips = 0;
    }

    private void ApplyVelocity(float forwardSpeed, float dt)
    {
        float drive = ForwardDrive(forwardSpeed, dt);
        velocity = trackForward * drive + trackRight * lateralVelocity + burstVelocity;
        if (obstacleContact) velocity = RemoveMotionIntoObstacle(velocity);

        obstacleContact = false;
        obstacleNormalSum = Vector3.zero;

        velocity.y = rb.linearVelocity.y;
        rb.linearVelocity = velocity;
        lastCommandedLateralSpeed = Vector3.Dot(velocity, trackRight);
        burstVelocity = Vector3.MoveTowards(burstVelocity, Vector3.zero, burstFade * dt);
    }

    private float ForwardDrive(float forwardSpeed, float dt)
    {
        float drive = forwardSpeed;
        if (obstacleContact) drive = LimitDriveAlongObstacleFace(drive, forwardSpeed);
        if (retreatTimer > 0f)
        {
            retreatTimer -= dt;
            drive = -Mathf.Min(6f, forwardSpeed);
        }
        return drive;
    }

    // At full drive an angled face deflects us its own way, sometimes into a dead end; easing off lets escapeSide win.
    private float LimitDriveAlongObstacleFace(float drive, float forwardSpeed)
    {
        Vector3 normal = obstacleNormalSum.normalized;
        float normalForward = Vector3.Dot(normal, trackForward);
        float normalSideways = Vector3.Dot(normal, trackRight);
        if (normalForward >= -0.01f) return drive;
        float driveThatSlidesTowardEscape = lateralVelocity * normalSideways / -normalForward;
        return Mathf.Max(Mathf.Min(drive, driveThatSlidesTowardEscape), -forwardSpeed * 0.5f);
    }

    private Vector3 RemoveMotionIntoObstacle(Vector3 desiredVelocity)
    {
        Vector3 normal = obstacleNormalSum.normalized;
        float intoObstacle = Vector3.Dot(desiredVelocity, normal);
        if (intoObstacle < 0f) desiredVelocity -= intoObstacle * normal;
        return desiredVelocity;
    }

    private void UpdateLean(float strafeCap, float dt)
    {
        float targetLean = Mathf.Clamp(lateralVelocity / Mathf.Max(strafeCap, 0.01f), -1f, 1f) * maxLeanAngle;
        lean = Mathf.Lerp(lean, targetLean, 1f - Mathf.Exp(-leanSmoothing * dt));
        rb.MoveRotation(Quaternion.Euler(0f, startAngle + lean, 0f));
    }

    private void SlideOffObstacle(float strafeCap, float forwardSpeed, float actualLateralSpeed, float dt)
    {
        Vector3 normal = obstacleNormalSum.normalized;
        float lateralPosition = Vector3.Dot(rb.position, trackRight);

        if (escapeSide == 0f) escapeSide = ChooseEscapeSide(normal, lateralPosition);
        FlipEscapeSideIfStalled(forwardSpeed, actualLateralSpeed, lateralPosition, dt);
        PushTowardEscapeSide(normal, strafeCap);
    }

    private float ChooseEscapeSide(Vector3 normal, float lateralPosition)
    {
        float normalSideways = Vector3.Dot(normal, trackRight);

        float opening = FindOpening(lateralPosition);
        if (!float.IsNaN(opening))
        {
            if (Mathf.Abs(opening - lateralPosition) > 0.05f) return Mathf.Sign(opening - lateralPosition);
            return Mathf.Sign(normalSideways == 0f ? 1f : normalSideways);
        }

        float side;
        if (Mathf.Abs(normalSideways) > 0.25f)
        {
            side = Mathf.Sign(normalSideways);
        }
        else
        {
            float fromObstacleCenter = lateralPosition - obstacleCenterLateral;
            if (Mathf.Abs(fromObstacleCenter) > 0.01f) side = Mathf.Sign(fromObstacleCenter);
            else side = steerInput != 0f ? Mathf.Sign(steerInput) : 1f;
        }

        // Near the track edge, the gap between an obstacle and the edge is usually a dead end.
        float offCenter = lateralPosition - trackCenterLateral;
        if (Mathf.Abs(offCenter) > trackHalfWidth - 2.5f && side == Mathf.Sign(offCenter)) side = -side;
        return side;
    }

    private void FlipEscapeSideIfStalled(float forwardSpeed, float actualLateralSpeed, float lateralPosition, float dt)
    {
        bool stalled = Mathf.Abs(actualLateralSpeed) < 1f && Vector3.Dot(rb.linearVelocity, trackForward) < forwardSpeed * 0.3f;
        escapeBlockedTimer = stalled ? escapeBlockedTimer + dt : 0f;
        if (escapeBlockedTimer <= deflectFlipTime) return;

        escapeBlockedTimer = 0f;
        escapeFlips++;
        if (escapeFlips < 2)
        {
            escapeSide = -escapeSide;
            return;
        }

        // Blocked both ways means we're wedged in a notch: back out briefly toward the opening.
        retreatTimer = 0.2f;
        escapeFlips = 0;
        float opening = FindOpening(lateralPosition);
        if (!float.IsNaN(opening) && Mathf.Abs(opening - lateralPosition) > 0.05f) escapeSide = Mathf.Sign(opening - lateralPosition);
    }

    private void PushTowardEscapeSide(Vector3 normal, float strafeCap)
    {
        float squareOnAmount = -Vector3.Dot(normal, trackForward);
        float push = deflectSpeed * Mathf.Lerp(0.5f, 1f, squareOnAmount);
        if (Mathf.Sign(lateralVelocity) == escapeSide)
            lateralVelocity = escapeSide * Mathf.Min(Mathf.Max(Mathf.Abs(lateralVelocity), push), strafeCap);
        else
            lateralVelocity = escapeSide * push;
    }

    private static readonly Collider[] overlapHits = new Collider[16];

    private float FindOpening(float lateralPosition)
    {
        if (col == null) return float.NaN;
        float probeRadius = Mathf.Min(col.bounds.extents.x, col.bounds.extents.z) * 0.9f;
        Vector3 center = col.bounds.center;
        float step = Mathf.Max(probeRadius, 0.5f);
        float firstSide = steerInput != 0f ? Mathf.Sign(steerInput) : 1f;

        for (float offset = step; offset <= trackHalfWidth * 2f; offset += step)
        {
            for (int attempt = 0; attempt < 2; attempt++)
            {
                float side = attempt == 0 ? firstSide : -firstSide;
                float candidate = lateralPosition + side * offset;
                if (Mathf.Abs(candidate - trackCenterLateral) > trackHalfWidth - probeRadius) continue;
                if (IsLaneClear(center + trackRight * (candidate - lateralPosition), probeRadius)) return candidate;
            }
        }
        return float.NaN;
    }

    private bool IsLaneClear(Vector3 from, float probeRadius)
    {
        for (float distance = 0f; distance <= openingLookAhead; distance += probeRadius * 1.5f)
        {
            // Rise with the uphill track so the probe doesn't sink into the ground ahead.
            Vector3 probe = from + trackForward * distance + Vector3.up * (distance * 0.2f);
            int hitCount = Physics.OverlapSphereNonAlloc(probe, probeRadius, overlapHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider hit = overlapHits[i];
                if (hit.attachedRigidbody == rb || IsGround(hit)) continue;
                return false;
            }
        }
        return true;
    }

    private bool IsGround(Collider other) => ((1 << other.gameObject.layer) & groundLayer.value) != 0;

    private void OnCollisionEnter(Collision c) => RecordObstacle(c);
    private void OnCollisionStay(Collision c) => RecordObstacle(c);

    private void RecordObstacle(Collision collision)
    {
        for (int i = 0; i < collision.contactCount; i++)
        {
            Vector3 normal = collision.GetContact(i).normal;
            bool isWalkableSurface = normal.y > 0.5f;
            if (isWalkableSurface) continue;

            normal.y = 0f;
            if (normal.sqrMagnitude < 0.0001f) continue;
            normal.Normalize();

            // Side walls just block; only surfaces ahead of us need sliding off.
            if (-Vector3.Dot(normal, trackForward) < deflectMinFacing) continue;

            obstacleNormalSum += normal;
            obstacleCenterLateral = Vector3.Dot(collision.collider.bounds.center, trackRight);
            obstacleContact = true;
        }
    }

    public void Boost(float boostAmount, AccuracyLevel level)
    {
        speed = Mathf.Clamp(speed + boostAmount, minSpeed, maxSpeed);
        Debug.Log($"Speed: {speed}");
        Debug.Log($"Accuracy: {level}");
    }

    public void Slow(float missPenalty)
    {
        speed = Mathf.Clamp(speed - missPenalty, minSpeed, maxSpeed);
        Debug.Log($"Missing speed: {speed}");
    }

    public void AttackBurst(Vector2 input)
    {
        if (!enabled) return;
        AttackDirection dir = Enemy.AttackDirectionFromVector2(input);

        switch (dir)
        {
            case AttackDirection.DIRECT:
                burstVelocity = trackForward * forwardBurst;
                animator.CrossFadeInFixedTime("AttackForward", .05f);
                PlaySound(attackSound1);

                break;
            case AttackDirection.HORIZONTAL:
                burstVelocity = trackRight * input.x * sideBurst;
                string attack = input.x > 0 ? "AttackRight" : "AttackLeft";
                animator.CrossFadeInFixedTime(attack, .05f);
                PlaySound(attackSound1);
                PlaySound(attackSound2);

                break;
            case AttackDirection.VERTICAL:
                burstVelocity = Vector3.zero;
                bool addedForce = false;
                if (input.y > 0 && IsGrounded())
                {
                    rb.AddForce(Vector3.up * input.y * burstVertical, ForceMode.VelocityChange);
                    addedForce = true;
                    PlaySound(up);

                }
                else if (input.y < 0)
                {
                    rb.AddForce(Vector3.up * input.y * burstVertical, ForceMode.VelocityChange);
                    addedForce = true;
                    PlaySound(down);

                }
                if (addedForce)
                {
                    attack = input.y > 0 ? "AttackUp" : "AttackDown";
                    animator.CrossFadeInFixedTime(attack, .05f);
                    PlaySound(attackSound1);
                }
                break;
        }
    }

    private float GroundRayLength => col.bounds.extents.y + distanceFromGround;

    private bool IsGrounded()
    {
        return Physics.Raycast(col.bounds.center, Vector3.down, GroundRayLength, groundLayer);
    }
}