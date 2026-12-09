using System;
using System.Numerics;

namespace Sanctum.Game
{
    internal sealed class MagicArrowLead
    {
        IntPtr enemy;
        Vector3 lastPosition, velocity;
        float lastTime, acquiredAt;
        internal bool Ready { get; private set; }

        internal bool CanRelease(float gameTime)
        {
            return Ready || (enemy != IntPtr.Zero && gameTime - acquiredAt >= .12f);
        }

        internal void Clear()
        {
            enemy = IntPtr.Zero;
            Ready = false;
            velocity = Vector3.Zero;
        }

        internal void Observe(IntPtr id, Vector3 position, float time)
        {
            float dt = time - lastTime;
            if (id != enemy || dt < 0f || dt > .25f)
            {
                Clear();
                enemy = id;
                acquiredAt = time;
            }
            else
            {
                Vector3 move = position - lastPosition;
                if (move.Length() > Math.Max(.65f, 12f * dt))
                {
                    velocity = Vector3.Zero;
                    Ready = false;
                }
                else
                {
                    // A rendered frame can repeat the previous physics position.
                    if (dt < .035f) return;
                    var sample = move / dt;
                    if (sample.LengthSquared() < .0004f) sample = Vector3.Zero;
                    velocity = !Ready || Vector3.Dot(sample, velocity) <= 0f
                        ? sample : Vector3.Lerp(velocity, sample, Math.Min(1f, dt / .06f));
                    Ready = true;
                }
            }
            lastTime = time;
            lastPosition = position;
        }

        // Follow the game's Arrow.FixedUpdate convention: gravity changes the velocity
        // before the arrow moves. Target velocity is measured on the scene clock.
        internal bool TryDirection(Vector3 offset, float speed, float gravity, float arrowScale,
            float fixedDelta, out Vector3 direction)
        {
            direction = Vector3.Zero;
            if (!Ready || speed <= .01f || arrowScale <= .001f || offset.LengthSquared() < .0001f) return false;
            float previous = 0f;
            for (int i = 1; i <= 64; i++)
            {
                float time = i * (2.25f / 64);
                var point = FutureOffset(offset, gravity, arrowScale, fixedDelta, time);
                float reach = speed * arrowScale * time;
                if (point.LengthSquared() <= reach * reach)
                {
                    for (int j = 0; j < 6; j++)
                    {
                        float middle = (previous + time) * .5f;
                        point = FutureOffset(offset, gravity, arrowScale, fixedDelta, middle);
                        reach = speed * arrowScale * middle;
                        if (point.LengthSquared() <= reach * reach) time = middle;
                        else previous = middle;
                    }
                    direction = Vector3.Normalize(FutureOffset(offset, gravity, arrowScale, fixedDelta, time));
                    return direction.LengthSquared() > .99f;
                }
                previous = time;
            }
            return false;
        }

        Vector3 FutureOffset(Vector3 offset, float gravity, float scale, float fixedDelta, float time)
        {
            var point = offset + velocity * time;
            point.Y += .5f * gravity * (scale * time) * (scale * (time + fixedDelta));
            return point;
        }
    }
}
