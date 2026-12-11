namespace Content.Trauma.Common.Knowledge;

public static class SkillProgression
{
    public const int MinSkillLevel = 0;
    public const int NeutralSkillLevel = 2;
    public const int MaxSkillLevel = 5;

    private static readonly int[] Thresholds = [40, 60, 90, 135, 200];

    public static float Effect(int level, float step = 0.1f)
        => 1f + (Math.Clamp(level, MinSkillLevel, MaxSkillLevel) - NeutralSkillLevel) * step;

    public static float Delay(int level, float step = 0.1f) => Effect(level, -step);

    public static int Threshold(int level)
        => level >= MaxSkillLevel ? 0 : Thresholds[Math.Max(MinSkillLevel, level)];

    public static (int Level, int Experience) Advance(int level, int experience, long gained, int cap)
    {
        cap = Math.Min(cap, MaxSkillLevel);
        if (gained <= 0 || level >= cap)
            return (level, experience);

        var remaining = experience + gained;
        while (level < cap && remaining >= Threshold(level))
        {
            remaining -= Threshold(level);
            level++;
        }

        return (level, level < cap ? (int) remaining : 0);
    }
}
