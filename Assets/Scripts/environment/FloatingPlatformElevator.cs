using UnityEngine;
using UnityEngine.Events;
using UnityEngine.Serialization;

/// <summary>
/// A jump-through platform that travels between two points, with acceleration and deceleration.
/// The start and end points are offsets from where the elevator is placed in the room.
/// Players standing on it follow its movement through the Moveable component on its collider,
/// so the elevator is moved by Rigidbody2D velocity (never by setting the transform directly).
/// </summary>
[DefaultExecutionOrder(EXECUTION_ORDER)]
[RequireComponent(typeof(Rigidbody2D))]
public class FloatingPlatformElevator : MonoBehaviour
{
    public enum ElevatorPoint { Start, End }

    //Start and End keep the same values as ElevatorPoint, so values saved in scenes before PlacedPosition was added still match
    public enum InitialPosition { Start, End, PlacedPosition }

    private enum ElevatorState { Stopped, Moving, Stopping, WaitingAtPoint }

    //Runs before the player movement scripts, so riders read this physics step's velocity instead of the previous one
    private const int EXECUTION_ORDER = -50;
    private const float PIXEL_SIZE = 0.125f;
    private const float MIN_SPEED = 0.01f;
    private const float MIN_ACCELERATION = 0.01f;
    private const float GIZMO_POINT_RADIUS = 0.15f;
    private static readonly Color GIZMO_START_COLOR = Color.green;
    private static readonly Color GIZMO_END_COLOR = Color.red;
    private static readonly Color GIZMO_PATH_COLOR = Color.yellow;

    [Header("Path (offsets from the placed position)")]
    [SerializeField] private Vector2 _startOffset = Vector2.zero;
    [SerializeField] private Vector2 _endOffset = new Vector2(0f, 8f);
    [Tooltip("Where the elevator stands when the room starts (and after a reset). PlacedPosition is where it's placed in the scene, " +
             "moved to the closest point on the path if it's not on it")]
    [SerializeField, FormerlySerializedAs("_initialPoint")] private InitialPosition _initialPosition = InitialPosition.Start;
    [Tooltip("Rounds the start and end points to the pixel grid, so the platform never stops between pixels")]
    [SerializeField] private bool _snapPointsToPixelGrid = true;

    [Header("Movement")]
    [SerializeField] private float _maxSpeed = 4f;
    [Tooltip("Used both when speeding up and when slowing down")]
    [SerializeField] private float _acceleration = 6f;
    [Tooltip("If true, the elevator keeps traveling back and forth. If false, it stops when it reaches a point")]
    [SerializeField] private bool _pingPong = true;
    [Tooltip("How long the elevator waits at a point before heading back (only used with ping pong)")]
    [SerializeField] private float _waitAtPointDuration = 1f;
    [Tooltip("If false, the elevator stays stopped until StartMoving, StartMovingUp or StartMovingDown is called")]
    [SerializeField] private bool _startMovingOnAwake = false;
    [Tooltip("Puts the elevator back at its initial point and state when the room is disabled")]
    [SerializeField] private bool _resetOnDisable = true;

    [Header("Events")]
    public UnityEvent OnStartedMoving;
    public UnityEvent OnStoppedMoving;

    private Rigidbody2D _rigidbody;
    private Vector2 _placedPosition;
    private Vector2 _startPosition;
    private Vector2 _endPosition;
    private Vector2 _pathDirection;
    private float _pathLength;
    private float _distanceFromStart;
    private float _speedAlongPath; //Positive means moving towards the end point
    private ElevatorPoint _targetPoint;
    private ElevatorState _state;
    private float _waitTimer;

    /// <summary>True while the elevator is traveling or slowing down, false while stopped or waiting at a point.</summary>
    public bool IsMoving => _state == ElevatorState.Moving || _state == ElevatorState.Stopping;

    /// <summary>The current velocity of the elevator.</summary>
    public Vector2 Velocity => _rigidbody.velocity;

    private void Awake()
    {
        _rigidbody = GetComponent<Rigidbody2D>();
        ConfigureRigidbody();

        _placedPosition = transform.position;
        _startPosition = GetPointPosition(_placedPosition, _startOffset);
        _endPosition = GetPointPosition(_placedPosition, _endOffset);
        _pathLength = Vector2.Distance(_startPosition, _endPosition);
        _pathDirection = _pathLength > 0f ? (_endPosition - _startPosition) / _pathLength : Vector2.zero;

        ResetElevator();
    }

    private void OnDisable()
    {
        if (_resetOnDisable)
            ResetElevator();
    }

    private void OnValidate()
    {
        _maxSpeed = Mathf.Max(MIN_SPEED, _maxSpeed);
        _acceleration = Mathf.Max(MIN_ACCELERATION, _acceleration);
        _waitAtPointDuration = Mathf.Max(0f, _waitAtPointDuration);
    }

    /// <summary>
    /// Starts (or resumes) moving towards the current target point.
    /// After stopping at a point, the target is the other point.
    /// </summary>
    public void StartMoving()
    {
        if (_state == ElevatorState.Moving)
            return;

        if (IsAtPoint(_targetPoint))
            _targetPoint = GetOppositePoint(_targetPoint);

        BeginMoving();
    }

    /// <summary>Starts moving towards whichever of the two points is higher up.</summary>
    public void StartMovingUp()
    {
        StartMovingTowards(_endPosition.y >= _startPosition.y ? ElevatorPoint.End : ElevatorPoint.Start);
    }

    /// <summary>Starts moving towards whichever of the two points is further down.</summary>
    public void StartMovingDown()
    {
        StartMovingTowards(_endPosition.y >= _startPosition.y ? ElevatorPoint.Start : ElevatorPoint.End);
    }

    /// <summary>
    /// Starts moving towards the given point. Reverses smoothly if the elevator is moving the other way.
    /// If the elevator is already at that point, it waits there and then heads back when ping pong is on,
    /// otherwise nothing happens.
    /// </summary>
    public void StartMovingTowards(ElevatorPoint point)
    {
        if (IsAtPoint(point) && _speedAlongPath == 0f)
        {
            if (_pingPong && !IsMoving)
            {
                _targetPoint = GetOppositePoint(point);
                StartWaitingAtPoint();
            }
            return;
        }

        _targetPoint = point;
        if (_state != ElevatorState.Moving)
            BeginMoving();
    }

    /// <summary>Slows the elevator down to a stop. StartMoving resumes towards the same target point.</summary>
    public void StopMoving()
    {
        if (_state == ElevatorState.Moving)
        {
            _state = ElevatorState.Stopping;
        }
        else if (_state == ElevatorState.WaitingAtPoint)
        {
            _state = ElevatorState.Stopped;
        }
    }

    /// <summary>Puts the elevator back at its initial position and in its initial state, without any movement.</summary>
    public void ResetElevator()
    {
        if (_rigidbody == null)
            return;

        _distanceFromStart = GetInitialDistanceFromStart();
        _speedAlongPath = 0f;
        _waitTimer = 0f;
        //From the start or the placed position, StartMoving heads for the end point first
        _targetPoint = _initialPosition == InitialPosition.End ? ElevatorPoint.Start : ElevatorPoint.End;
        _state = _startMovingOnAwake ? ElevatorState.Moving : ElevatorState.Stopped;

        Vector2 initialPosition = GetPositionOnPath(_distanceFromStart);
        _rigidbody.velocity = Vector2.zero;
        _rigidbody.position = initialPosition;
        transform.position = new Vector3(initialPosition.x, initialPosition.y, transform.position.z);
    }

    private void FixedUpdate()
    {
        float deltaTime = Time.fixedDeltaTime;

        switch (_state)
        {
            case ElevatorState.Moving:
                UpdateMoving(deltaTime);
                break;
            case ElevatorState.Stopping:
                UpdateStopping(deltaTime);
                break;
            case ElevatorState.WaitingAtPoint:
                UpdateWaiting(deltaTime);
                break;
        }

        ApplyPathPositionThroughVelocity(deltaTime);
    }

    private void UpdateMoving(float deltaTime)
    {
        float targetDistance = GetDistanceOfPoint(_targetPoint);
        float remainingDistance = targetDistance - _distanceFromStart;
        float directionToTarget = Mathf.Sign(remainingDistance);
        float absoluteRemainingDistance = Mathf.Abs(remainingDistance);

        //Speed limit that lets the elevator brake to a stop exactly at the target: v = sqrt(2 * a * d)
        float brakingSpeedLimit = Mathf.Sqrt(2f * _acceleration * absoluteRemainingDistance);
        float allowedSpeed = Mathf.Min(_maxSpeed, brakingSpeedLimit);

        //Negative while still moving away from the target after a reversal
        float speedTowardsTarget = _speedAlongPath * directionToTarget;
        speedTowardsTarget = Mathf.MoveTowards(speedTowardsTarget, allowedSpeed, _acceleration * deltaTime);

        float step = speedTowardsTarget * deltaTime;
        if (step >= absoluteRemainingDistance)
        {
            ArriveAtTarget();
            return;
        }

        _speedAlongPath = speedTowardsTarget * directionToTarget;
        _distanceFromStart += step * directionToTarget;
        ClampToPath();
    }

    private void UpdateStopping(float deltaTime)
    {
        _speedAlongPath = Mathf.MoveTowards(_speedAlongPath, 0f, _acceleration * deltaTime);
        float previousDistance = _distanceFromStart;
        _distanceFromStart += _speedAlongPath * deltaTime;

        //Never brake past the target point
        float targetDistance = GetDistanceOfPoint(_targetPoint);
        bool passedTarget = (previousDistance - targetDistance) * (_distanceFromStart - targetDistance) < 0f;
        if (passedTarget)
        {
            _distanceFromStart = targetDistance;
            _speedAlongPath = 0f;
        }

        ClampToPath();

        if (_speedAlongPath == 0f)
        {
            _state = ElevatorState.Stopped;
            if (IsAtPoint(_targetPoint))
                _targetPoint = GetOppositePoint(_targetPoint);
            OnStoppedMoving?.Invoke();
        }
    }

    private void UpdateWaiting(float deltaTime)
    {
        _waitTimer -= deltaTime;
        if (_waitTimer <= 0f)
            BeginMoving();
    }

    private void ArriveAtTarget()
    {
        _distanceFromStart = GetDistanceOfPoint(_targetPoint);
        _speedAlongPath = 0f;
        _targetPoint = GetOppositePoint(_targetPoint);

        if (_pingPong)
            StartWaitingAtPoint();
        else
            _state = ElevatorState.Stopped;

        OnStoppedMoving?.Invoke();
    }

    private void BeginMoving()
    {
        bool wasStationary = _state == ElevatorState.Stopped || _state == ElevatorState.WaitingAtPoint;
        _state = ElevatorState.Moving;
        if (wasStationary)
            OnStartedMoving?.Invoke();
    }

    private void StartWaitingAtPoint()
    {
        _state = ElevatorState.WaitingAtPoint;
        _waitTimer = _waitAtPointDuration;
    }

    //Moves the kinematic body with velocity so riders (via Moveable) can read and copy it
    private void ApplyPathPositionThroughVelocity(float deltaTime)
    {
        Vector2 desiredPosition = GetPositionOnPath(_distanceFromStart);
        _rigidbody.velocity = (desiredPosition - _rigidbody.position) / deltaTime;
    }

    private void ConfigureRigidbody()
    {
        _rigidbody.bodyType = RigidbodyType2D.Kinematic;
        _rigidbody.gravityScale = 0f;
        _rigidbody.useFullKinematicContacts = true;
        _rigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
        _rigidbody.constraints = RigidbodyConstraints2D.FreezeRotation;
    }

    private void ClampToPath()
    {
        float clampedDistance = Mathf.Clamp(_distanceFromStart, 0f, _pathLength);
        if (clampedDistance != _distanceFromStart)
        {
            _distanceFromStart = clampedDistance;
            _speedAlongPath = 0f;
        }
    }

    private Vector2 GetPointPosition(Vector2 placedPosition, Vector2 offset)
    {
        Vector2 position = placedPosition + offset;
        return _snapPointsToPixelGrid ? SnapToPixelGrid(position) : position;
    }

    private Vector2 GetPositionOnPath(float distanceFromStart)
    {
        return _startPosition + _pathDirection * distanceFromStart;
    }

    private float GetDistanceOfPoint(ElevatorPoint point)
    {
        return point == ElevatorPoint.Start ? 0f : _pathLength;
    }

    private float GetInitialDistanceFromStart()
    {
        switch (_initialPosition)
        {
            case InitialPosition.End:
                return _pathLength;
            case InitialPosition.PlacedPosition:
                return GetClosestDistanceOnPath(_placedPosition);
            default:
                return 0f;
        }
    }

    private float GetClosestDistanceOnPath(Vector2 position)
    {
        float distanceAlongPath = Vector2.Dot(position - _startPosition, _pathDirection);
        return Mathf.Clamp(distanceAlongPath, 0f, _pathLength);
    }

    private bool IsAtPoint(ElevatorPoint point)
    {
        return Mathf.Approximately(_distanceFromStart, GetDistanceOfPoint(point));
    }

    private static ElevatorPoint GetOppositePoint(ElevatorPoint point)
    {
        return point == ElevatorPoint.Start ? ElevatorPoint.End : ElevatorPoint.Start;
    }

    private static Vector2 SnapToPixelGrid(Vector2 position)
    {
        return new Vector2(
            Mathf.Round(position.x / PIXEL_SIZE) * PIXEL_SIZE,
            Mathf.Round(position.y / PIXEL_SIZE) * PIXEL_SIZE);
    }

    private void OnDrawGizmosSelected()
    {
        Vector2 basePosition = Application.isPlaying ? _placedPosition : (Vector2)transform.position;
        Vector2 startPosition = GetPointPosition(basePosition, _startOffset);
        Vector2 endPosition = GetPointPosition(basePosition, _endOffset);

        SpriteRenderer spriteRenderer = GetComponent<SpriteRenderer>();
        Vector3 platformSize = spriteRenderer != null ? spriteRenderer.bounds.size : Vector3.one;

        Gizmos.color = GIZMO_PATH_COLOR;
        Gizmos.DrawLine(startPosition, endPosition);

        Gizmos.color = GIZMO_START_COLOR;
        Gizmos.DrawWireCube(startPosition, platformSize);
        Gizmos.DrawSphere(startPosition, GIZMO_POINT_RADIUS);

        Gizmos.color = GIZMO_END_COLOR;
        Gizmos.DrawWireCube(endPosition, platformSize);
        Gizmos.DrawSphere(endPosition, GIZMO_POINT_RADIUS);
    }
}
