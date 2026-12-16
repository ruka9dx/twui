using System;

namespace Twui
{
    // Animation values from Emil Kowalski's
    // design-engineering skills
    // (github.com/emilkowalski/skills):
    // strong ease-out cubic-bezier(0.23, 1, 0.32, 1)
    // for entrances, UI durations under 300ms,
    // scale from 0.95 + opacity, never scale(0).
    internal static class Anim
    {
        // Entrance duration for modals/popovers.
        public const double EnterMs = 200.0;
        // Exit is faster than enter.
        public const double ExitMs = 150.0;

        // cubic-bezier(0.23, 1, 0.32, 1) solved
        // for y given x=t (Newton iterations).
        public static double EaseOut(double t)
        {
            if (t <= 0) return 0;
            if (t >= 1) return 1;
            double x = t;
            for (int i = 0; i < 5; i++)
            {
                double cx = Cubic(x, 0.23, 0.32) - t;
                double dx = CubicD(x, 0.23, 0.32);
                if (Math.Abs(dx) < 1e-6) break;
                x -= cx / dx;
            }
            return Cubic(x, 1.0, 1.0);
        }

        private static double Cubic(
            double t, double p1, double p2)
        {
            double u = 1 - t;
            return 3 * u * u * t * p1
                + 3 * u * t * t * p2
                + t * t * t;
        }

        private static double CubicD(
            double t, double p1, double p2)
        {
            double u = 1 - t;
            return 3 * u * u * p1
                + 6 * u * t * (p2 - p1)
                + 3 * t * t * (1 - p2);
        }
    }
}
