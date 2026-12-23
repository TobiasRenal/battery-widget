using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media;

namespace BatteryWidget;

public partial class MainWindow
{
    // A released widget settles on a timed curve. Neighbors keep their
    // continuous spring so they can change direction during a drag.
    private sealed class WidgetSlide(Action<Pixel> move, Action settled)
    {
        private readonly Stopwatch elapsed = new();
        private Pixel target, last, origin;
        private bool gridSnap;
        private double x, y, vx, vy;
        internal bool Running => elapsed.IsRunning;

        internal void Go(Bounds current, Pixel destination, bool gridDrop = false)
        {
            if (Running && gridSnap && (destination.X != target.X || destination.Y != target.Y))
                Stop();
            target = destination;
            if (!SystemParameters.ClientAreaAnimation)
            {
                Stop();
                if (current.Left != target.X || current.Top != target.Y) move(target);
                settled();
                return;
            }
            if (Running) return;
            if (current.Left == target.X && current.Top == target.Y)
            {
                settled();
                return;
            }
            gridSnap = gridDrop;
            origin = last = new Pixel(current.Left, current.Top);
            x = last.X;
            y = last.Y;
            vx = vy = 0;
            elapsed.Restart();
            CompositionTarget.Rendering += Frame;
        }

        // Exact critically damped solution for a fixed target over one frame.
        private static void Advance(ref double position, ref double velocity, int goal, double dt, double decay)
        {
            double offset = position - goal;
            double impulse = velocity + Response * offset;
            double next = (offset + impulse * dt) * decay;
            // Retargeting closer while moving fast can otherwise cross the new edge.
            if (offset * next <= 0)
            {
                position = goal;
                velocity = 0;
                return;
            }
            position = goal + next;
            velocity = (velocity - Response * impulse * dt) * decay;
        }

        private const double Response = 31;

        private void Frame(object? sender, EventArgs e)
        {
            if (gridSnap)
            {
                double t = Math.Min(1, elapsed.Elapsed.TotalMilliseconds / 280);
                double ease = t * t * (3 - 2 * t);
                x = origin.X + (target.X - origin.X) * ease;
                y = origin.Y + (target.Y - origin.Y) * ease;
            }
            else
            {
                double dt = Math.Min(elapsed.Elapsed.TotalSeconds, .05);
                elapsed.Restart();
                double decay = Math.Exp(-Response * dt);
                Advance(ref x, ref vx, target.X, dt, decay);
                Advance(ref y, ref vy, target.Y, dt, decay);
            }
            var point = new Pixel((int)Math.Round(x), (int)Math.Round(y));
            if (point.X != last.X || point.Y != last.Y)
            {
                last = point;
                move(point);
            }
            if (point.X != target.X || point.Y != target.Y || Math.Abs(vx) + Math.Abs(vy) > 24) return;
            Stop();
            settled();
        }

        internal void Stop()
        {
            if (!Running) return;
            CompositionTarget.Rendering -= Frame;
            elapsed.Reset();
        }
    }
}
