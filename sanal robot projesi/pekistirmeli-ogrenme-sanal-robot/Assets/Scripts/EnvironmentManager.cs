using System.Collections.Generic;
using UnityEngine;

public class EnvironmentManager : MonoBehaviour
{
    public enum EnvironmentMode
    {
        Training,
        Test
    }

    public enum EpisodeEndReason
    {
        None,
        ObstacleCollision,
        TargetReached,
        OutOfBounds
    }

    [Header("Environment Mode")]
    [SerializeField]
    private EnvironmentMode mode = EnvironmentMode.Training;

    [Header("References")]
    [SerializeField]
    private Transform robot;

    [SerializeField]
    private Transform spawnPoint;

    [SerializeField]
    private Transform target;

    [SerializeField]
    private Transform obstacleRoot;

    [Header("Arena Settings")]
    [SerializeField]
    private float minX = -8f;

    [SerializeField]
    private float maxX = 8f;

    [SerializeField]
    private float minZ = -8f;

    [SerializeField]
    private float maxZ = 8f;

    [Header("Target Placement")]
    [SerializeField]
    private bool randomizeTargetInTraining = true;

    [SerializeField]
    private bool randomizeTargetInTest = false;

    [SerializeField]
    private float minTargetDistanceFromSpawn = 6f;

    [Header("Obstacle Placement")]
    [SerializeField]
    private bool randomizeObstaclesInTest = true;

    [SerializeField]
    private float minDistanceFromSpawn = 2.5f;

    [SerializeField]
    private float minDistanceFromTarget = 2.5f;

    [SerializeField]
    private float minDistanceBetweenObstacles = 2f;

    [SerializeField]
    private int maxPlacementAttempts = 100;

    [Header("Episode & Benchmark Settings")]
    [SerializeField]
    private float targetReachDistance = 1.2f;

    [SerializeField]
    private int benchmarkEpisodeCount = 100;

    private readonly List<Obstacle> obstacles = new List<Obstacle>();
    private Rigidbody robotRigidbody;
    private bool obstacleHit = false;

    private Vector3 targetInitialPosition;
    private Quaternion targetInitialRotation;

    // Benchmark (Test Modu) takip deðiþkenleri
    private bool episodeInitialized = false;
    private bool episodeRecorded = false;
    private float episodeStartStraightDistance = 0f;
    private float episodeTraveledDistance = 0f;
    private Vector3 lastRobotPosition;

    private int testEpisodesCompleted = 0;
    private int testSuccessCount = 0;
    private int testCollisionCount = 0;
    private int testTimeoutOrBoundsCount = 0;
    private float totalPathEfficiencySum = 0f;

    private Vector3 AreaCenter => transform.parent != null ? transform.parent.position : transform.position;

    private void Awake()
    {
        if (robot != null)
        {
            robotRigidbody = robot.GetComponent<Rigidbody>();
        }

        if (target != null)
        {
            targetInitialPosition = target.position;
            targetInitialRotation = target.rotation;
        }

        if (obstacleRoot == null)
        {
            Debug.LogError("EnvironmentManager: Obstacle Root atanmamýþ!");
            return;
        }

        Obstacle[] foundObstacles = obstacleRoot.GetComponentsInChildren<Obstacle>();
        obstacles.AddRange(foundObstacles);

        foreach (Obstacle obstacle in obstacles)
        {
            obstacle.SaveInitialTransform();
        }
    }

    private void FixedUpdate()
    {
        if (mode == EnvironmentMode.Test && episodeInitialized && !episodeRecorded && robot != null)
        {
            episodeTraveledDistance += HorizontalDistance(robot.position, lastRobotPosition);
            lastRobotPosition = robot.position;
        }
    }

    public void ResetEnvironment()
    {
        // Önceki bölüm çarpma veya hedefe ulaþma olmadan (MaxStep zaman aþýmýyla) bittiyse test sayacýna iþle
        if (mode == EnvironmentMode.Test && episodeInitialized && !episodeRecorded)
        {
            RecordTestEpisode(EpisodeEndReason.OutOfBounds);
        }

        obstacleHit = false;

        ResetRobot();
        ResetTarget();

        if (mode == EnvironmentMode.Training || randomizeObstaclesInTest)
        {
            RandomizeObstacles();
        }
        else
        {
            ResetObstaclesToInitialPositions();
        }

        if (robot != null && target != null)
        {
            episodeInitialized = true;
            episodeRecorded = false;
            episodeTraveledDistance = 0f;
            lastRobotPosition = robot.position;
            episodeStartStraightDistance = HorizontalDistance(robot.position, target.position);
        }
    }

    private void ResetRobot()
    {
        if (robot == null || spawnPoint == null)
        {
            return;
        }

        robot.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);

        if (robotRigidbody != null)
        {
            robotRigidbody.linearVelocity = Vector3.zero;
            robotRigidbody.angularVelocity = Vector3.zero;
        }
    }

    private void ResetTarget()
    {
        if (target == null)
        {
            return;
        }

        bool shouldRandomizeTarget =
            (mode == EnvironmentMode.Training && randomizeTargetInTraining) ||
            (mode == EnvironmentMode.Test && randomizeTargetInTest);

        if (shouldRandomizeTarget)
        {
            Vector3 center = AreaCenter;
            bool targetPlaced = false;

            for (int attempt = 0; attempt < maxPlacementAttempts; attempt++)
            {
                Vector3 candidateTarget = new Vector3(
                    center.x + Random.Range(minX, maxX),
                    targetInitialPosition.y,
                    center.z + Random.Range(minZ, maxZ)
                );

                if (spawnPoint != null && HorizontalDistance(candidateTarget, spawnPoint.position) < minTargetDistanceFromSpawn)
                {
                    continue;
                }

                target.SetPositionAndRotation(candidateTarget, targetInitialRotation);
                targetPlaced = true;
                break;
            }

            if (!targetPlaced)
            {
                target.SetPositionAndRotation(targetInitialPosition, targetInitialRotation);
            }
        }
        else
        {
            target.SetPositionAndRotation(targetInitialPosition, targetInitialRotation);
        }
    }

    private void ResetObstaclesToInitialPositions()
    {
        foreach (Obstacle obstacle in obstacles)
        {
            obstacle.ResetObstacle();
        }
    }

    private void RandomizeObstacles()
    {
        List<Vector3> placedPositions = new List<Vector3>();
        Vector3 center = AreaCenter;

        foreach (Obstacle obstacle in obstacles)
        {
            bool positionFound = false;

            for (int attempt = 0; attempt < maxPlacementAttempts; attempt++)
            {
                Vector3 candidatePosition = new Vector3(
                    center.x + Random.Range(minX, maxX),
                    obstacle.transform.position.y,
                    center.z + Random.Range(minZ, maxZ)
                );

                if (!IsValidObstaclePosition(candidatePosition, placedPositions))
                {
                    continue;
                }

                obstacle.SetPosition(candidatePosition);
                placedPositions.Add(candidatePosition);
                positionFound = true;
                break;
            }

            if (!positionFound)
            {
                Debug.LogWarning(obstacle.name + " için uygun rastgele pozisyon bulunamadý.");
            }
        }
    }

    private bool IsValidObstaclePosition(Vector3 candidate, List<Vector3> placedPositions)
    {
        if (spawnPoint != null)
        {
            if (HorizontalDistance(candidate, spawnPoint.position) < minDistanceFromSpawn)
            {
                return false;
            }
        }

        if (target != null)
        {
            if (HorizontalDistance(candidate, target.position) < minDistanceFromTarget)
            {
                return false;
            }
        }

        foreach (Vector3 otherPosition in placedPositions)
        {
            if (HorizontalDistance(candidate, otherPosition) < minDistanceBetweenObstacles)
            {
                return false;
            }
        }

        return true;
    }

    private float HorizontalDistance(Vector3 a, Vector3 b)
    {
        Vector2 pointA = new Vector2(a.x, a.z);
        Vector2 pointB = new Vector2(b.x, b.z);
        return Vector2.Distance(pointA, pointB);
    }

    public void RegisterObstacleHit()
    {
        obstacleHit = true;
    }

    public void NotifyEpisodeEnd(EpisodeEndReason reason)
    {
        RecordTestEpisode(reason);
    }

    public EpisodeEndReason CheckEpisodeEnd()
    {
        if (obstacleHit)
        {
            RecordTestEpisode(EpisodeEndReason.ObstacleCollision);
            return EpisodeEndReason.ObstacleCollision;
        }

        if (robot == null)
        {
            return EpisodeEndReason.None;
        }

        if (target != null)
        {
            float distanceToTarget = HorizontalDistance(robot.position, target.position);
            if (distanceToTarget <= targetReachDistance)
            {
                RecordTestEpisode(EpisodeEndReason.TargetReached);
                return EpisodeEndReason.TargetReached;
            }
        }

        Vector3 localPos = robot.localPosition;
        if (
            localPos.y < -1f ||
            localPos.x < -10.5f ||
            localPos.x > 10.5f ||
            localPos.z < -10.5f ||
            localPos.z > 10.5f
        )
        {
            RecordTestEpisode(EpisodeEndReason.OutOfBounds);
            return EpisodeEndReason.OutOfBounds;
        }

        return EpisodeEndReason.None;
    }

    private void RecordTestEpisode(EpisodeEndReason reason)
    {
        if (mode != EnvironmentMode.Test || episodeRecorded)
        {
            return;
        }

        episodeRecorded = true;
        testEpisodesCompleted++;

        if (reason == EpisodeEndReason.TargetReached)
        {
            testSuccessCount++;
            float safeTraveled = Mathf.Max(episodeTraveledDistance, episodeStartStraightDistance);
            float efficiency = episodeStartStraightDistance > 0f
                ? Mathf.Clamp01(episodeStartStraightDistance / safeTraveled) * 100f
                : 100f;
            totalPathEfficiencySum += efficiency;
        }
        else if (reason == EpisodeEndReason.ObstacleCollision)
        {
            testCollisionCount++;
        }
        else
        {
            testTimeoutOrBoundsCount++;
        }

        if (testEpisodesCompleted >= benchmarkEpisodeCount)
        {
            float successRate = (testSuccessCount / (float)testEpisodesCompleted) * 100f;
            float collisionRate = (testCollisionCount / (float)testEpisodesCompleted) * 100f;
            float timeoutRate = (testTimeoutOrBoundsCount / (float)testEpisodesCompleted) * 100f;
            float avgEfficiency = testSuccessCount > 0 ? totalPathEfficiencySum / testSuccessCount : 0f;

            string areaName = transform.parent != null ? transform.parent.name : gameObject.name;
            Debug.Log(
                $"=== [{areaName}] {testEpisodesCompleted} BÖLÜMLÜK TEST SONUCU ===\n" +
                $"Baþarý Oraný (Hedefe Ulaþma): %{successRate:F1} ({testSuccessCount}/{testEpisodesCompleted})\n" +
                $"Çarpýþma Oraný: %{collisionRate:F1} ({testCollisionCount}/{testEpisodesCompleted})\n" +
                $"Zaman Aþýmý / Sýnýr Dýþý: %{timeoutRate:F1} ({testTimeoutOrBoundsCount}/{testEpisodesCompleted})\n" +
                $"Ortalama Rota Verimliliði: %{avgEfficiency:F1}"
            );

            ResetBenchmarkStats();
        }
    }

    [ContextMenu("TEST - Reset Benchmark Stats")]
    public void ResetBenchmarkStats()
    {
        testEpisodesCompleted = 0;
        testSuccessCount = 0;
        testCollisionCount = 0;
        testTimeoutOrBoundsCount = 0;
        totalPathEfficiencySum = 0f;
    }

    [ContextMenu("TEST - Reset Environment")]
    private void TestResetEnvironment()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Önce Play tuþuna basmalýsýn.");
            return;
        }
        ResetEnvironment();
    }

    [ContextMenu("TEST - Check Episode End")]
    private void TestCheckEpisodeEnd()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Önce Play moduna gir.");
            return;
        }
        Debug.Log("Episode sonucu: " + CheckEpisodeEnd());
    }

    [ContextMenu("TEST - Simulate Obstacle Hit")]
    private void TestSimulateObstacleHit()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("Önce Play moduna gir.");
            return;
        }
        RegisterObstacleHit();
        Debug.Log("Episode sonucu: " + CheckEpisodeEnd());
    }
}