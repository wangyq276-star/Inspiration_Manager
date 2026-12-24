using InspirationManager.Models;

namespace InspirationManager.Services;

public static class DailyReview
{
    /// <summary>按本地日期为种子打乱条目：同一天顺序固定，次日自动换一批。</summary>
    public static List<Item> Pick(IReadOnlyList<Item> items, DateOnly day)
    {
        var result = new List<Item>(items);
        // 自写 LCG（数值取自 Numerical Recipes），跨进程 / 跨运行时结果一致
        uint state = unchecked((uint)day.DayNumber * 2654435761u + 1013904223u);
        for (int i = result.Count - 1; i > 0; i--)
        {
            state = unchecked(state * 1664525u + 1013904223u);
            int j = (int)((state >> 8) % (uint)(i + 1));
            (result[i], result[j]) = (result[j], result[i]);
        }
        return result;
    }
}
