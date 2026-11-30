using UnityEngine;
using Unity.MLAgents;
using Unity.MLAgents.Sensors;
using Unity.MLAgents.Actuators;

using EpisodeEndReason = EnvironmentManager.EpisodeEndReason;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

[RequireComponent(typeof(RobotMovement))]
public class RobotObstacleAgent : Agent
{
    [Header("Hedef ve Hareket Ayarları")]
    public Transform target;
    public float moveSpeed = 5f;
    public float turnSpeed = 180f;

    [Header("Güvenli Mesafe (Proximity) Ayarları")]
    [SerializeField] private float obstacleSafeDistance = 2.0f;
    [SerializeField] private float proximityPenaltyScale = 0.005f;

    private Rigidbody rb;
    private RobotMovement movement;
    private Vector3 startPos;
    private Quaternion startRot;

    [Header("Ortam Yönetimi")]
    [SerializeField] private EnvironmentManager environmentManager;

    private bool episodeEnding;
    private float previousDistanceToTarget;
    private float previousTurnInput;
    private readonly Collider[] nearbyColliders = new Collider[24];

    // Robot hız gözlemi takibi
    private Vector3 lastFixedPosition;
    private float lastFixedYaw;
    private Vector2 currentLocalVelocity;
    private float currentYawRate;

    public override void Initialize()
    {
        rb = GetComponent<Rigidbody>();
        movement = GetComponent<RobotMovement>();
        startPos = transform.localPosition;
        startRot = transform.localRotation;
    }

    public override void OnEpisodeBegin()
    {
        episodeEnding = false;
        previousTurnInput = 0f;

        if (environmentManager == null)
        {
            Debug.LogError("EnvironmentManager atanmamış!");
            return;
        }

        environmentManager.ResetEnvironment();

        movement.ResetPose(
            transform.position,
            transform.rotation
        );

        lastFixedPosition = transform.position;
        lastFixedYaw = transform.eulerAngles.y;
        currentLocalVelocity = Vector2.zero;
        currentYawRate = 0f;

        if (target != null)
        {
            previousDistanceToTarget = Vector3.Distance(transform.localPosition, target.localPosition);
        }
    }

    private void FixedUpdate()
    {
        float dt = Time.fixedDeltaTime;
        if (dt <= 0f) return;

        Vector3 worldDelta = transform.position - lastFixedPosition;
        Vector3 localVel = transform.InverseTransformDirection(worldDelta / dt);

        float maxMove = Mathf.Max(moveSpeed, 0.01f);
        currentLocalVelocity = new Vector2(
            Mathf.Clamp(localVel.x / maxMove, -1.5f, 1.5f),
            Mathf.Clamp(localVel.z / maxMove, -1.5f, 1.5f)
        );

        float deltaYaw = Mathf.DeltaAngle(lastFixedYaw, transform.eulerAngles.y);
        float maxTurn = Mathf.Max(turnSpeed, 1f);
        currentYawRate = Mathf.Clamp((deltaYaw / dt) / maxTurn, -1.5f, 1.5f);

        lastFixedPosition = transform.position;
        lastFixedYaw = transform.eulerAngles.y;
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        if (target != null)
        {
            // 1. Hedefe olan yön vektörü (3 Gözlem: X, Y, Z)
            Vector3 dirToTarget = (target.localPosition - transform.localPosition).normalized;
            sensor.AddObservation(dirToTarget);

            // 2. Hedefe olan mesafe (1 Gözlem)
            float distanceToTarget = Vector3.Distance(transform.localPosition, target.localPosition);
            sensor.AddObservation(distanceToTarget);
        }
        else
        {
            sensor.AddObservation(Vector3.zero);
            sensor.AddObservation(0f);
        }

        // 3. Robotun mevcut ileri yönü (3 Gözlem: X, Y, Z)
        sensor.AddObservation(transform.forward);

        // 4. Robotun yerel hızı (2 Gözlem: yan ve ileri/geri hız)
        sensor.AddObservation(currentLocalVelocity);

        // 5. Robotun açısal dönüş hızı (1 Gözlem) -> Toplam = 10 Gözlem
        sensor.AddObservation(currentYawRate);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        float moveInput = actions.ContinuousActions[0];
        float turnInput = actions.ContinuousActions[1];

        movement.Move(moveInput, turnInput, moveSpeed, turnSpeed);

        // Yaklaşma ödülü
        if (target != null)
        {
            float currentDistance = Vector3.Distance(transform.localPosition, target.localPosition);
            float distanceDelta = previousDistanceToTarget - currentDistance;
            AddReward(distanceDelta * 0.03f);
            previousDistanceToTarget = currentDistance;
        }

        // Sürüş akıcılığı
        float turnDelta = Mathf.Abs(turnInput - previousTurnInput);
        AddReward(-0.0003f * turnDelta);
        previousTurnInput = turnInput;

        // Hareketli engellere fazla yaklaşma (güvenli mesafe) cezası
        ApplyObstacleProximityPenalty();

        // Adım cezası
        AddReward(-0.0005f);

        if (!episodeEnding && transform.localPosition.y < -1.0f)
        {
            episodeEnding = true;
            if (environmentManager != null)
            {
                environmentManager.NotifyEpisodeEnd(EpisodeEndReason.OutOfBounds);
            }
            AddReward(-2.0f);
            EndEpisode();
        }
    }

    private void ApplyObstacleProximityPenalty()
    {
        if (obstacleSafeDistance <= 0f || proximityPenaltyScale <= 0f)
        {
            return;
        }

        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, obstacleSafeDistance, nearbyColliders);
        float closestDist = obstacleSafeDistance;

        for (int i = 0; i < hitCount; i++)
        {
            Collider col = nearbyColliders[i];
            if (col == null || !col.CompareTag("Obstacle"))
            {
                continue;
            }

            Vector3 closestPoint = col.ClosestPoint(transform.position);
            float dist = Vector2.Distance(
                new Vector2(transform.position.x, transform.position.z),
                new Vector2(closestPoint.x, closestPoint.z)
            );

            if (dist < closestDist)
            {
                closestDist = dist;
            }
        }

        if (closestDist < obstacleSafeDistance)
        {
            float dangerRatio = 1f - (closestDist / obstacleSafeDistance);
            AddReward(-proximityPenaltyScale * dangerRatio);
        }
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var continuousActions = actionsOut.ContinuousActions;
#if ENABLE_INPUT_SYSTEM
        var keyboard = Keyboard.current;
        continuousActions[0] = keyboard == null ? 0f :
            ((keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) ? 1f : 0f) -
            ((keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) ? 1f : 0f);
        continuousActions[1] = keyboard == null ? 0f :
            ((keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) ? 1f : 0f) -
            ((keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) ? 1f : 0f);
#else
        continuousActions[0] = Input.GetAxis("Vertical");
        continuousActions[1] = Input.GetAxis("Horizontal");
#endif
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (episodeEnding) return;

        if (collision.gameObject.CompareTag("Target"))
        {
            episodeEnding = true;
            if (environmentManager != null)
            {
                environmentManager.NotifyEpisodeEnd(EpisodeEndReason.TargetReached);
            }
            AddReward(2.5f);
            EndEpisode();
        }
        else if (collision.gameObject.CompareTag("Obstacle") || collision.gameObject.CompareTag("Wall"))
        {
            episodeEnding = true;
            if (environmentManager != null)
            {
                environmentManager.NotifyEpisodeEnd(EpisodeEndReason.ObstacleCollision);
            }
            AddReward(-2.0f);
            EndEpisode();
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (episodeEnding) return;

        if (other.CompareTag("Target"))
        {
            episodeEnding = true;
            if (environmentManager != null)
            {
                environmentManager.NotifyEpisodeEnd(EpisodeEndReason.TargetReached);
            }
            AddReward(2.5f);
            EndEpisode();
        }
        else if (other.CompareTag("Obstacle") || other.CompareTag("Wall"))
        {
            episodeEnding = true;
            if (environmentManager != null)
            {
                environmentManager.NotifyEpisodeEnd(EpisodeEndReason.ObstacleCollision);
            }
            AddReward(-2.0f);
            EndEpisode();
        }
    }

    private void FinishEpisodeIfNeeded(EpisodeEndReason reason)
    {
        if (episodeEnding || reason == EpisodeEndReason.None)
            return;

        episodeEnding = true;

        if (environmentManager != null)
        {
            environmentManager.NotifyEpisodeEnd(reason);
        }

        if (reason == EpisodeEndReason.TargetReached)
        {
            AddReward(2.5f);
        }
        else if (
            reason == EpisodeEndReason.ObstacleCollision ||
            reason == EpisodeEndReason.OutOfBounds
        )
        {
            AddReward(-2.0f);
        }

        EndEpisode();
    }
}