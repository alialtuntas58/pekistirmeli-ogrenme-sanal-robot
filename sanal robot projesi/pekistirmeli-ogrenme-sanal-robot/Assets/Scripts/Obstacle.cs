using UnityEngine;

public class Obstacle : MonoBehaviour
{
    public enum MoveAxis
    {
        X,
        Z,
        RandomPerEpisode
    }

    [Header("Hareket Ayarları")]
    [SerializeField] private bool isMoving = false;
    [SerializeField] private MoveAxis moveAxis = MoveAxis.RandomPerEpisode;
    [SerializeField] private float moveSpeed = 2.5f;
    [SerializeField] private float moveDistance = 3.5f;
    [SerializeField] private float arenaLimit = 8.2f;

    private Vector3 initialPosition;
    private Quaternion initialRotation;

    private Vector3 anchorLocalPosition;
    private Vector3 activeAxis = Vector3.right;
    private float currentOffset = 0f;
    private float direction = 1f;
    private Transform arenaRoot;

    private void Awake()
    {
        EnvironmentManager env = GetComponentInParent<EnvironmentManager>();
        if (env != null && env.transform.parent != null)
        {
            arenaRoot = env.transform.parent;
        }
        else
        {
            arenaRoot = transform.root;
        }
    }

    public void SaveInitialTransform()
    {
        initialPosition = transform.position;
        initialRotation = transform.rotation;
        anchorLocalPosition = transform.localPosition;
    }

    public void ResetObstacle()
    {
        transform.SetPositionAndRotation(
            initialPosition,
            initialRotation
        );
        anchorLocalPosition = transform.localPosition;
        ResetMotionState();
    }

    public void SetPosition(Vector3 newPosition)
    {
        transform.position = newPosition;
        anchorLocalPosition = transform.localPosition;
        ResetMotionState();
    }

    private void ResetMotionState()
    {
        currentOffset = 0f;
        direction = Random.value > 0.5f ? 1f : -1f;

        if (moveAxis == MoveAxis.X)
        {
            activeAxis = Vector3.right;
        }
        else if (moveAxis == MoveAxis.Z)
        {
            activeAxis = Vector3.forward;
        }
        else
        {
            activeAxis = Random.value > 0.5f ? Vector3.right : Vector3.forward;
        }
    }

    private void FixedUpdate()
    {
        if (!isMoving)
        {
            return;
        }

        float step = direction * moveSpeed * Time.fixedDeltaTime;
        currentOffset += step;

        if (Mathf.Abs(currentOffset) >= moveDistance)
        {
            currentOffset = Mathf.Sign(currentOffset) * moveDistance;
            direction *= -1f;
        }

        transform.localPosition = anchorLocalPosition + activeAxis * currentOffset;

        // Engel saha duvarlarına çarpıp dışarı taşmasın diye yerel sınır kontrolü
        if (arenaRoot != null)
        {
            Vector3 posInArena = arenaRoot.InverseTransformPoint(transform.position);
            bool hitWall = false;

            if (posInArena.x > arenaLimit)
            {
                posInArena.x = arenaLimit;
                hitWall = true;
            }
            else if (posInArena.x < -arenaLimit)
            {
                posInArena.x = -arenaLimit;
                hitWall = true;
            }

            if (posInArena.z > arenaLimit)
            {
                posInArena.z = arenaLimit;
                hitWall = true;
            }
            else if (posInArena.z < -arenaLimit)
            {
                posInArena.z = -arenaLimit;
                hitWall = true;
            }

            if (hitWall)
            {
                transform.position = arenaRoot.TransformPoint(posInArena);
                currentOffset = Vector3.Dot(transform.localPosition - anchorLocalPosition, activeAxis);
                direction *= -1f;
            }
        }
    }
}