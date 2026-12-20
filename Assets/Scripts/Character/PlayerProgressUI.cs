using TMPro;
using UnityEngine;

public class PlayerProgressUI : MonoBehaviour
{
    public static PlayerProgressUI Instance { get; private set; }

    public string PlayerName { get; private set; } = string.Empty;
    public int? Level { get; private set; }
    public decimal? ExperienceFraction { get; private set; }
    public long? SkillPoints { get; private set; }
    public bool PointsDisabled { get; private set; }
    public event System.Action Changed;

    [SerializeField]
    private TMP_Text nameText;

    [SerializeField]
    private TMP_Text levelText;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    internal void ResetProgress()
    {
        Level = null;
        ExperienceFraction = null;
        PlayerName = string.Empty;
        if (nameText) nameText.text = string.Empty;
        if (levelText) levelText.text = string.Empty;
        SetPoints(null);
    }

    internal void SetPoints(SkillPointSession points)
    {
        PointsDisabled = points?.Disabled == true;
        SkillPoints = points?.Ready == true && !PointsDisabled ? points.Balance : (long?)null;
        Changed?.Invoke();
    }

    public void SetName(string playerName)
    {
        PlayerName = playerName ?? string.Empty;
        nameText.text =
            playerName;
        Changed?.Invoke();
    }

    public void SetProgress(
        int level,
        long experience,
        long currentLevelExperience,
        long nextLevelExperience)
    {
        if (level < 1 || level > 99) return;
        Level = level;
        ExperienceFraction = null;
        // At the cap there is no level 100 interval. Subtract before converting
        // to a floating-point bar width so adjacent Int64 floors stay distinct.
        if (level == 99) ExperienceFraction = 1m;
        else if (currentLevelExperience >= 0 && nextLevelExperience > currentLevelExperience &&
                 experience >= currentLevelExperience && experience <= nextLevelExperience)
            ExperienceFraction = (decimal)(experience - currentLevelExperience) /
                                 (nextLevelExperience - currentLevelExperience);
        levelText.text =
            $"Level {level}";
        Changed?.Invoke();
    }
}
