using UnityEngine;

namespace LmpClient.Systems.SafetyBubble
{
    public class SpawnPointLocation
    {
        public readonly double Latitude;
        public readonly double Longitude;
        public readonly double Altitude;
        public Transform Transform;
        public readonly CelestialBody Body;

        public Vector3d Position => Transform != null && Transform.gameObject != null && Transform.gameObject.activeInHierarchy
            ? (Vector3d)Transform.position
            : Body.GetWorldSurfacePosition(Latitude, Longitude, Altitude);

        public SpawnPointLocation(Transform transform, double latitude, double longitude, double altitude, CelestialBody celestialBody)
        {
            Transform = transform;
            Latitude = latitude;
            Longitude = longitude;
            Altitude = altitude;
            Body = celestialBody;
        }

        public SpawnPointLocation(PSystemSetup.SpaceCenterFacility.SpawnPoint spawnPoint, CelestialBody celestialBody)
        {
            Transform = spawnPoint.GetSpawnPointTransform();
            Latitude = spawnPoint.latitude;
            Longitude = spawnPoint.longitude;
            Altitude = spawnPoint.altitude;
            Body = celestialBody;
        }

        public SpawnPointLocation(LaunchSite.SpawnPoint spawnPoint, CelestialBody celestialBody)
        {
            Transform = spawnPoint.GetSpawnPointTransform();
            Latitude = spawnPoint.latitude;
            Longitude = spawnPoint.longitude;
            Altitude = spawnPoint.altitude;
            Body = celestialBody;
        }
    }
}
