using System;
using System.Collections.Generic;

namespace Chinese_Name.utils;

internal static class ArmyFormationCore
{
    internal static float AverageSpeed(double total, int count) => count > 0 ? (float)(total / count) : 0;

    internal static float MarchBudgetScale(float individual, float taskMultiplier, float marchPace) =>
        marchPace / (individual * taskMultiplier);

    internal static bool Ready(int arrived, int participants) => (long)arrived * 5 >= (long)participants * 4;

    internal static bool AtSlot(float x, float y, float slotX, float slotY, bool moving)
    {
        float dx = x - slotX, dy = y - slotY;
        return !moving && dx * dx + dy * dy <= .36f;
    }

    internal static (int X, int Y) MarchDirection(int deltaX, int deltaY)
    {
        if (deltaX == 0 && deltaY == 0) return (0, 0);
        double angle = Math.Round(Math.Atan2(deltaY, deltaX) / (Math.PI / 4)) * (Math.PI / 4);
        return ((int)Math.Round(Math.Cos(angle)), (int)Math.Round(Math.Sin(angle)));
    }

    internal static int PlanMarch(IArmyRouteMap map, int endpoint, (int X, int Y) direction,
        int count, List<int> slots)
    {
        slots.Clear();
        if (count == 0 || direction == (0, 0) || !map.CanWalk(endpoint)) return 0;
        int width = Math.Max(5, 1 + 2 * (int)Math.Ceiling(Math.Sqrt(count + 1d) / 3.5));
        int otherRows = count / width;
        int frontRows = otherRows / 3;
        int rearRows = otherRows - frontRows;
        var (x, y) = map.Position(endpoint);
        var (dx, dy) = direction;
        int maxWidth = AddMarchRow(map, x, y, -dy, dx, width, count, false, slots);
        for (int row = 1; row <= rearRows && slots.Count < count; row++)
        {
            // Fill the rows around the endpoint before assigning the rear of the formation.
            if (row <= frontRows && CanStep(map, x + dx * (row - 1), y + dy * (row - 1), dx, dy))
                maxWidth = Math.Max(maxWidth, AddMarchRow(map, x + dx * row, y + dy * row,
                    -dy, dx, width, count, true, slots));
            else frontRows = 0;
            if (!CanStep(map, x - dx * (row - 1), y - dy * (row - 1), -dx, -dy))
                break;
            maxWidth = Math.Max(maxWidth, AddMarchRow(map, x - dx * row, y - dy * row,
                -dy, dx, width, count, true, slots));
        }
        return maxWidth;
    }

    private static int AddMarchRow(IArmyRouteMap map, int x, int y, int dx, int dy,
        int width, int count, bool includeCentre, List<int> slots)
    {
        if (includeCentre && slots.Count < count) slots.Add(map.TileAt(x, y));
        int half = 0;
        while (half < width / 2 && slots.Count < count &&
            CanStep(map, x + dx * half, y + dy * half, dx, dy) &&
            CanStep(map, x - dx * half, y - dy * half, -dx, -dy))
        {
            half++;
            slots.Add(map.TileAt(x + dx * half, y + dy * half));
            if (slots.Count < count) slots.Add(map.TileAt(x - dx * half, y - dy * half));
        }
        return 1 + 2 * half;
    }

    internal static bool MarchDistanceEnough(IArmyRouteMap map, int follower, int endpoint, int destination)
    {
        int distance = map.Estimate(follower, destination);
        int original = map.Estimate(follower, endpoint);
        return distance >= 4 && (long)distance * 4 >= (long)original * 3;
    }

    private static bool CanStep(IArmyRouteMap map, int x, int y, int dx, int dy) =>
        map.CanWalk(map.TileAt(x + dx, y + dy)) && (dx == 0 || dy == 0 ||
        map.CanWalk(map.TileAt(x + dx, y)) && map.CanWalk(map.TileAt(x, y + dy)));
}
