using UnityEngine;

public class RemotePlayer : MonoBehaviour, ITargetable
{

    public string GuildName { get; private set; } = string.Empty;
    public event System.Action<string> GuildChanged;

    public void SetGuildName(string guildName)
    {
        guildName = guildName ?? string.Empty;
        if (GuildName == guildName) return;
        GuildName = guildName;
        GuildChanged?.Invoke(GuildName);
    }

    public int PlayerId { get; private set; }

    public string PlayerName { get; private set; } = string.Empty;

    public string Title { get; private set; } = string.Empty;

    public int ObjectId =>
    PlayerId;

    public string Name =>
        PlayerName;

    // Render slightly behind the 10 Hz movement feed so ordinary frames have
    // two received poses to interpolate between, including across small delays.
    private const double PlaybackDelay = 0.15;
    private struct Sample
    {
        public double Time;
        public Vector3 Position;
        public Quaternion Rotation;
    }
    private readonly System.Collections.Generic.Queue<Sample> _samples = new(8);
    private Sample _previous;
    private Sample _latest;

    private Animator _animator;
    internal void BindAnimator(Animator animator) => _animator = animator;

    private float _lastMovementTime = float.NegativeInfinity;
    private bool _hasFacing;
    private ulong? _revision;

    [SerializeField]
    private float _movementTimeout = 0.2f;

    public void Initialize(
        int playerId,
        string playerName,
        string title)
    {
        PlayerId = playerId;

        PlayerName = playerName;
        Title = title;
        
        _hasFacing = false;
        _revision = null;
        _samples.Clear();
        _lastMovementTime = float.NegativeInfinity;

        _animator =
            GetComponentInChildren<Animator>();

        if (_animator == null)
        {
            Debug.LogWarning(
                $"RemotePlayer {playerId} has no Animator.");
        }

        SetMoving(false);
    }

    private void Update()
    {
        if (!_hasFacing) return;
        double playback = Time.unscaledTimeAsDouble - PlaybackDelay;
        while (_samples.Count > 0 && _samples.Peek().Time <= playback)
            _previous = _samples.Dequeue();

        Sample next = _samples.Count > 0 ? _samples.Peek() : _latest;
        float t = next.Time > _previous.Time
            ? Mathf.Clamp01((float)((playback - _previous.Time) / (next.Time - _previous.Time)))
            : 1f;
        transform.SetPositionAndRotation(Vector3.Lerp(_previous.Position, next.Position, t),
            Quaternion.Slerp(_previous.Rotation, next.Rotation, t));

        bool isMoving =
            Time.time - _lastMovementTime <
            _movementTimeout;

        SetMoving(isMoving);
    }

    public void SetTargetPosition(
        Vector3 position,
        float rotationY)
    {
        if (!_hasFacing)
        {
            Snap(position, rotationY);
            return;
        }
        double now = Time.unscaledTimeAsDouble;
        if (now - _latest.Time > 2 * PlaybackDelay)
        {
            // Resume from the held pose after an idle interval.
            _samples.Clear();
            _previous = _latest;
            _previous.Time = now - PlaybackDelay;
        }
        else if (_latest.Time > _previous.Time && now > _latest.Time)
        {
            _samples.Enqueue(_latest);
        }
        _lastMovementTime = position != _latest.Position ? Time.time : float.NegativeInfinity;
        _latest = new Sample { Time = now, Position = position, Rotation = Quaternion.Euler(0, rotationY, 0) };
    }

    internal void Relocate(PlayerPose pose)
    {
        if (_revision.HasValue && pose.Revision <= _revision.Value) return;
        _revision = pose.Revision;
        CombatSession.Current?.Cues.Visuals.Forget(("P",pose.SessionId));
        Snap(new Vector3(pose.X, pose.Y, pose.Z), pose.Yaw);
    }

    private void Snap(Vector3 position, float yaw)
    {
        _hasFacing = true;
        _samples.Clear();
        _latest = new Sample { Time = Time.unscaledTimeAsDouble, Position = position, Rotation = Quaternion.Euler(0, yaw, 0) };
        _previous = _latest;
        transform.SetPositionAndRotation(position, _latest.Rotation);
        _lastMovementTime = float.NegativeInfinity;
        SetMoving(false);
    }

    public void SetTitle(
    string title)
    {
        Title =
            title;

        PlayerNameplate playerNameplate =
            GetComponentInChildren<PlayerNameplate>();

        if (playerNameplate == null)
            return;

        playerNameplate.SetPlayerInfo(
            PlayerName,
            Title);
    }

    internal void ShowBasicAttack()
    {
        // Playback only. Never drive remote facing or movement from an impact.
        if (_animator && _animator.isActiveAndEnabled && _animator.runtimeAnimatorController &&
            _animator.HasState(0, AttackState)) _animator.Play(AttackState, 0, 0f);
    }

    private static readonly int AttackState = Animator.StringToHash("Base Layer.Attacking");

    private void SetMoving(bool moving)
    {
        if (_animator == null)
            return;

        _animator.SetBool(
            "Moving",
            moving);
    }
    public void Select()
    {
        OverheadTargetIndicator.SetFor(this, TargetIndicatorState.Selected);
    }

    public void Deselect()
    {
        OverheadTargetIndicator.SetFor(this, TargetIndicatorState.None);
    }
}
