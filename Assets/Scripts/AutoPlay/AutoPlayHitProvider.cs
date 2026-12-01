using System;
using System.Collections.Generic;
using System.Linq;

public static class AutoPlayHitProvider
{
    public static Dictionary<AutoPlaySkillLevel, int[]> _autoPlayHitWeights = new()
    {
        { AutoPlaySkillLevel.C,         new int[] { 25, 275, 325, 250, 125 } },
        { AutoPlaySkillLevel.CPlus,     new int[] { 50, 300, 350, 200, 100 } },
        { AutoPlaySkillLevel.B,         new int[] { 100, 300, 375, 150, 75 } },
        { AutoPlaySkillLevel.BPlus,     new int[] { 200, 300, 325, 100, 75 } },
        { AutoPlaySkillLevel.A,         new int[] { 200, 375, 300, 75, 50 } },
        { AutoPlaySkillLevel.APlus,     new int[] { 350, 375, 150, 75, 50 } },
        { AutoPlaySkillLevel.S,         new int[] { 350, 425, 175, 25, 25 } },
        { AutoPlaySkillLevel.SPlus,     new int[] { 450, 390, 125, 20, 15 } },
        { AutoPlaySkillLevel.SS,        new int[] { 600, 305, 75, 15, 5 } },
        { AutoPlaySkillLevel.M,         new int[] { 700, 245, 50, 5, 0 } },
        { AutoPlaySkillLevel.Perfect,   new int[] { 1000, 0, 0, 0, 0 } }
    };
    public static JudgeResult GetAutoPlayJudgeResult(AutoPlaySkillLevel skillLevel, bool allowCrit)
    {
        if (skillLevel == AutoPlaySkillLevel.None)
        {
            throw new ArgumentException("Attempted to use AutoPlayJudgeResult on player not using autoplay.");
        }

        var weights = _autoPlayHitWeights[skillLevel];
        var total = weights.Sum();
        var randomValue = UnityEngine.Random.Range(0, total);

        var cumulative = 0;
        JudgeResult result = JudgeResult.Miss;

        for (int i = 0; i < weights.Length; i++)
        {
            cumulative += weights[i];
            if (randomValue < cumulative)
            {
                result = (JudgeResult)i;
                break;
            }
        }

        if (!allowCrit && result == JudgeResult.Crit)
        {
            result = JudgeResult.Perfect;
        }

        return result;
    }
}