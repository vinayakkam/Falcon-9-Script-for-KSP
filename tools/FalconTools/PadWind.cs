// The wind at the pad, a different one for every launch. The vapour from the vents and the launch cloud drift with it.
using UnityEngine;

namespace FalconTools
{
    public static class PadWind
    {
        static int scene = -1;
        static float turn, speed;

        public static Vector3 At(Vessel ship)    // m/s
        {
            int now = HighLogic.LoadedScene.GetHashCode() * 31 + (FlightDriver.fetch != null ? FlightDriver.fetch.GetInstanceID() : 0);
            if (now != scene)
            {
                scene = now;
                System.Random dice = new System.Random();
                turn = (float)dice.NextDouble() * 360;
                speed = 2 + 4 * (float)dice.NextDouble();
            }
            Vector3 up = ship.upAxis;
            return Quaternion.AngleAxis(turn, up) * Vector3.ProjectOnPlane(ship.mainBody.bodyTransform.up, up).normalized * speed;
        }
    }
}
