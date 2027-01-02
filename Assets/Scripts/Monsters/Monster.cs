using UnityEngine;

public class Monster : MonoBehaviour, ITargetable
{
    [SerializeField] private HealthBar _healthBar;
    [SerializeField] private int _maxHp = 100;

    [Header("Network Movement")]
    [SerializeField] private float _positionSmoothing = 12f;
    [SerializeField] private float _rotationSmoothing = 12f;

    private int _objectId;
    private int _currentHp;
    private Animator _animator;
    private bool _isDead;
    private MonsterAI _ai;

    private Vector3 _serverTargetPosition;
    private Quaternion _serverTargetRotation;
    private bool _hasServerMovementTarget;

    public Animator Animator => _animator;

    public bool HasServerHealth { get; private set; }
    public event System.Action<int, int, bool> ServerHealthChanged;

    public int CurrentHp => _currentHp;
    public int MaxHp => _maxHp;
    public bool IsDead => _isDead;
    // Packet 131 describes this session's threat relationship only.
    internal bool HasLocalAggro { get; private set; }

    internal void SetLocalAggro(bool acquired)
    {
        if (!_isDead && isActiveAndEnabled) HasLocalAggro = acquired;
    }
    public int ObjectId => _objectId;

    private string _name;

    public string Name => _name;

    public int TemplateId { get; private set; }
    public int VisualTemplateId { get; private set; }
    public NpcType Type { get; private set; }
    public void SetTemplateIdentity(int templateId, int visualId, NpcType type)
    { TemplateId = templateId; VisualTemplateId = visualId; Type = type; }

    public void CopySpawnSettings(Monster source)
    {
        _maxHp = source._maxHp;
        _positionSmoothing = source._positionSmoothing;
        _rotationSmoothing = source._rotationSmoothing;
        if (source._healthBar) _healthBar = Instantiate(source._healthBar, transform, false);
    }
    private void Awake()
    {
        _animator =
            GetComponentInChildren<Animator>(true);

        _ai =
            GetComponent<MonsterAI>();

        _currentHp =
            _maxHp;

        _serverTargetPosition =
            transform.position;

        _serverTargetRotation =
            transform.rotation;



        if (_healthBar != null)
        {
            _healthBar.SetHealth(
                _currentHp,
                _maxHp);
        }
    }

    private void Update()
    {
        UpdateServerMovement(Time.deltaTime);
    }

    internal void UpdateServerMovement(float deltaTime)
    {
        if (!_hasServerMovementTarget)
            return;

        if (_isDead)
            return;

        float positionT =
            1f -
            Mathf.Exp(
                -_positionSmoothing *
                deltaTime);

        float rotationT =
            1f -
            Mathf.Exp(
                -_rotationSmoothing *
                deltaTime);


        transform.SetPositionAndRotation(
Vector3.Lerp(
                transform.position,
                _serverTargetPosition,
                positionT),
Quaternion.Slerp(
                transform.rotation,
                _serverTargetRotation,
                rotationT));
        float remainingDistance =
            Vector3.Distance(
                transform.position,
                _serverTargetPosition);

        if (remainingDistance <= 0.02f)
        {

            transform.SetPositionAndRotation(
_serverTargetPosition,
_serverTargetRotation);
            _hasServerMovementTarget =
                false;

            if (_ai != null)
            {
                _ai.SetServerRunning(
                    false);
            }
        }
    }

    public void SetServerMovement(
        Vector3 position,
        float rotation)
    {
        if (_isDead || !isActiveAndEnabled) return;
        _serverTargetPosition =
            position;

        _serverTargetRotation =
            Quaternion.Euler(
                0f,
                rotation,
                0f);

        _hasServerMovementTarget =
            true;

        if (_ai != null)
        {
            _ai.SetServerRunning((position - transform.position).sqrMagnitude > 0.0004f);
        }
    }

    public void SetObjectId(
        int objectId)
    {
        _objectId = objectId;
        HasLocalAggro = false;
        _ai = GetComponent<MonsterAI>();
        _ai?.ResetServerMotion();
    }


    public void SetNpcName(
        string name,
        string title = "")
    {
        _name = name;

        if (TryGetComponent<WorldNameplate>(out var nameplate))
        {
            nameplate.SetInfo(
                name,
                title);
        }
    }


    public void Select()
    {
        if (_isDead) return;
        OverheadTargetIndicator.SetFor(this, TargetIndicatorState.Selected);
    }

    public void Deselect()
    {
        OverheadTargetIndicator.SetFor(this, TargetIndicatorState.None);
    }

    public void TakeDamage(
        int damage)
    {
        if (_isDead)
            return;

        if (damage <= 0)
            return;

        _currentHp -=
            damage;

        if (_currentHp < 0)
        {
            _currentHp =
                0;
        }

        if (_healthBar != null)
        {
            _healthBar.SetHealth(
                _currentHp,
                _maxHp);
        }

        if (_currentHp <= 0)
        {
            Die();
        }

    }

    public void SetServerHealth(
        int currentHp,
        int maxHp)
    {
        bool firstSnapshot = !HasServerHealth;
        if (_isDead || !isActiveAndEnabled) return;
        _maxHp = Mathf.Max(1, maxHp);
        _currentHp = Mathf.Clamp(currentHp, 0, _maxHp);
        HasServerHealth = true;
        ServerHealthChanged?.Invoke(_currentHp, _maxHp, firstSnapshot);

        if (_healthBar != null)
        {
            _healthBar.SetHealth(
                _currentHp,
                maxHp);
        }

        if (_currentHp <= 0)
        {
            Die();
            return;
        }


    }

    internal void ShowServerAttack()
    {
        if (!_isDead && isActiveAndEnabled) _ai?.ShowServerAttack();
    }

    private void OnDisable()
    {
        HasLocalAggro = false;
        _hasServerMovementTarget = false;
        _ai?.ResetServerMotion();
        if (TargetManager.Instance && ReferenceEquals(TargetManager.Instance.CurrentTarget, this))
            TargetManager.Instance.ClearTarget(false);
    }

    private void Die()
    {
        if (_isDead) return;
        CombatSession.Current?.Death("M",ObjectId);
        HasLocalAggro = false;
        _ai?.ResetServerMotion();
        LocalPlayer.Instance?.GetComponent<PlayerCombat>()?.OnTargetUnavailable(this);
        _isDead =
            true;
        if (TargetManager.Instance && ReferenceEquals(TargetManager.Instance.CurrentTarget, this))
            TargetManager.Instance.ClearTarget(false);
        else TargetManager.Instance?.ClearAttackTarget(this);

        _hasServerMovementTarget =
            false;

        Deselect();

        SetDeathState(true);
    }

    private void SetDeathState(bool dead)
    {
        if (!_animator || !_animator.runtimeAnimatorController) return;
        foreach (var parameter in _animator.parameters)
        {
            if (parameter.name != "Death") continue;
            if (parameter.type == AnimatorControllerParameterType.Bool)
                _animator.SetBool("Death", dead);
            else if (parameter.type == AnimatorControllerParameterType.Trigger)
            {
                if (dead) _animator.SetTrigger("Death");
                else _animator.ResetTrigger("Death");
            }
            return;
        }
    }

    public void RespawnFromServer(
        Vector3 position,
        float rotation)
    {
        CombatSession.Current?.Respawn("M",ObjectId);
        HasLocalAggro = false;
        gameObject.SetActive(
            true);


        transform.SetPositionAndRotation(
position,
Quaternion.Euler(
                0f,
                rotation,
                0f));
        _serverTargetPosition =
            position;

        _serverTargetRotation =
            transform.rotation;

        _hasServerMovementTarget =
            false;

        _isDead =
            false;
        HasServerHealth = false;

        _currentHp =
            _maxHp;

        if (_healthBar != null)
        {
            _healthBar.SetHealth(
                _currentHp,
                _maxHp);
        }

        if (_animator != null)
        {
            _animator.Rebind();
            SetDeathState(false);
            _animator.Update(
                0f);
        }

        if (_ai != null)
        {
            _ai.ResetAfterRespawn();
        }
    }

    public void DespawnFromServer()
    {
        CombatSession.Current?.Removed("M",ObjectId);
        LocalPlayer.Instance?.GetComponent<PlayerCombat>()?.OnTargetUnavailable(this);
        _hasServerMovementTarget =
            false;

        if (TargetManager.Instance != null &&
            ReferenceEquals(
                TargetManager.Instance.CurrentTarget,
                this))
        {
            TargetManager.Instance.ClearTarget(false);
        }

        _ai?.ResetServerMotion();
        gameObject.SetActive(false);
    }
}
