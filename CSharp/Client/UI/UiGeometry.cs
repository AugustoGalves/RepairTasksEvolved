#if CLIENT
using System;
using Microsoft.Xna.Framework;

namespace RepairTasksEvolved.Client.UI
{
    /// <summary>
    /// Utilitários geométricos sem alocação para layout, hit-testing e sprites nos minigames.
    /// </summary>
    public static class UiGeometry
    {
        public static bool ContainsPoint(Rectangle rect, Vector2 point)
        {
            return point.X >= rect.X &&
                   point.X < rect.Right &&
                   point.Y >= rect.Y &&
                   point.Y < rect.Bottom;
        }

        public static bool IsPointInCircle(Vector2 point, Vector2 center, float radius)
        {
            if (radius < 0f)
            {
                return false;
            }

            float dx = point.X - center.X;
            float dy = point.Y - center.Y;
            return (dx * dx + dy * dy) <= (radius * radius);
        }

        public static Rectangle OffsetRect(Rectangle rect, int dx, int dy)
            => new Rectangle(rect.X + dx, rect.Y + dy, rect.Width, rect.Height);

        public static Rectangle OffsetRect(Rectangle rect, Point offset)
            => new Rectangle(rect.X + offset.X, rect.Y + offset.Y, rect.Width, rect.Height);

        public static Rectangle OffsetRect(Rectangle rect, Vector2 offset)
            => new Rectangle(rect.X + (int)offset.X, rect.Y + (int)offset.Y, rect.Width, rect.Height);

        public static float EaseOutCubic(float t)
        {
            float inv = 1f - Math.Clamp(t, 0f, 1f);
            return 1f - inv * inv * inv;
        }
    }
}
#endif