using YemekDestek.Web.Domain;

namespace YemekDestek.Web.Services;

/// <summary>
/// The single definition of queue order, shared by the live position display and the final allocation:
/// carried-over priority first (by previous waitlist position), then first come, first served.
/// </summary>
public static class Queue
{
    public static IOrderedEnumerable<T> Order<T>(IEnumerable<T> items, Func<T, bool> hasPriority, Func<T, int?> priorityRank, Func<T, DateTime> createdAt, Func<T, int> id) =>
        items.OrderByDescending(hasPriority)
            .ThenBy(x => priorityRank(x) ?? int.MaxValue)
            .ThenBy(createdAt)
            .ThenBy(id);

    public static IOrderedEnumerable<MealApplication> Order(IEnumerable<MealApplication> applications) =>
        Order(applications, a => a.HasPriority, a => a.PriorityRank, a => a.CreatedAt, a => a.Id);
}
