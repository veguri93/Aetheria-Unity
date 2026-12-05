using UnityEngine;

public class PlayerMovementNetwork : MonoBehaviour
{
    private float _lastSentYaw;
    private GameServerConnection _connection;

    private Vector3 _lastSentPosition;
    private float _sendTimer;
    private bool _spawnReceived;

    [SerializeField] private float _sendInterval = 0.1f;
    [SerializeField] private float _positionThreshold = 0.05f;

    public void OnSpawnReceived()
    {
        _spawnReceived = true;

        _lastSentPosition = transform.position;
        _lastSentYaw = transform.eulerAngles.y;
        _sendTimer = 0f;
    }

    private void Update()
    {
        if (!_spawnReceived)
            return;

        if (_connection == null)
        {
            _connection =
                FindAnyObjectByType<GameServerConnection>();

            if (_connection == null)
                return;
        }

        _sendTimer += Time.deltaTime;

        if (_sendTimer < _sendInterval)
            return;

        _sendTimer = 0f;

        Vector3 currentPosition = transform.position;

        float yaw = transform.eulerAngles.y;
        if (Vector3.Distance(currentPosition, _lastSentPosition) < _positionThreshold &&
            Mathf.Abs(Mathf.DeltaAngle(_lastSentYaw, yaw)) < 0.1f)
            return;

        if (_connection.SendPlayerMove(currentPosition, yaw))
        {
            _lastSentPosition = currentPosition;
            _lastSentYaw = yaw;
        }
    }
}