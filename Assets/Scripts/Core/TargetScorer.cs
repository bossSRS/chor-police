// TargetScorer.cs
// Author: Sadikur Rahman
// Description: Score logic for CHOR or DAKAT role using ScoreConfig.

using UnityEngine;

public class TargetScorer : IScorable
{
    private readonly ScoreConfig config;

    public TargetScorer(ScoreConfig config)
    {
        this.config = config;
    }

    public void CalculateScore(PlayerData player, bool didPoliceWin, RoleType target)
    {
        // Non-target Chor/Dakat is not hunted this round and always earns their survival points
        if (player.Role != target)
        {
            if (player.Role == RoleType.CHOR)
                player.Score += config.chorSurviveScore;
            else if (player.Role == RoleType.DAKAT)
                player.Score += config.dakatSurviveScore;
            return;
        }

        if (!didPoliceWin)
        {
            // Target survived - full survival points
            if (player.Role == RoleType.CHOR)
                player.Score += config.chorSurviveScore;
            else if (player.Role == RoleType.DAKAT)
                player.Score += config.dakatSurviveScore;
        }
        else
        {
            // Target was caught - 0 points for that round
            Debug.Log($"{player.Name} ({player.Role}) was caught with 0 points");
        }
    }
}
