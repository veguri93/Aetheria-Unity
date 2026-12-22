using System.Collections.Generic;
using UnityEngine;

public static class SkillReuseTracker
{
    private class ReuseState
    {
        public float EndsAt;
        public float Duration;
    }

    private static readonly Dictionary<int, ReuseState>
        reuseStates = new();

    public static void StartReuse(
        int skillId,
        int durationMilliseconds)
    {
        if (skillId <= 0 ||
            durationMilliseconds <= 0)
        {
            return;
        }

        float duration =
            durationMilliseconds / 1000f;

        reuseStates[TrainingSession.Current?.Root(skillId) ?? skillId] =
            new ReuseState
            {
                EndsAt =
                    Time.unscaledTime + duration,

                Duration =
                    duration
            };
    }

    internal static void Sample(int root,long remainingMs)
    {
        if (remainingMs==0) { reuseStates.Remove(root); return; }
        float seconds=remainingMs/1000f;
        float duration=seconds;
        if(reuseStates.TryGetValue(root,out var prior) && prior.EndsAt>Time.unscaledTime)
            duration=Mathf.Max(duration,prior.Duration);
        reuseStates[root]=new ReuseState{EndsAt=Time.unscaledTime+seconds,Duration=duration};
    }

    public static bool TryGetReuse(
        int skillId,
        out float remaining,
        out float duration)
    {
        remaining = 0f;
        duration = 0f;
        skillId=TrainingSession.Current?.Root(skillId) ?? skillId;

        if (!reuseStates.TryGetValue(
                skillId,
                out ReuseState state))
        {
            return false;
        }

        remaining =
            state.EndsAt -
            Time.unscaledTime;

        duration =
            state.Duration;

        if (remaining <= 0f)
        {
            reuseStates.Remove(
                skillId);

            remaining = 0f;

            return false;
        }

        return true;
    }

    public static float GetNormalizedRemaining(
        int skillId)
    {
        if (!TryGetReuse(
                skillId,
                out float remaining,
                out float duration))
        {
            return 0f;
        }

        if (duration <= 0f)
            return 0f;

        return Mathf.Clamp01(
            remaining / duration);
    }

    public static void Clear()
    {
        reuseStates.Clear();
    }
}
