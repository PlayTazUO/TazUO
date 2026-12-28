#nullable enable

using ClassicUO.Configuration;
using ClassicUO.Game.GameObjects;

namespace ClassicUO.Game
{
    /// <summary>Shared distance rules for container and container-like windows.</summary>
    internal static class ContainerCloseRange
    {
        /// <summary>Configured distance at which open containers close.</summary>
        public static int Distance =>
            ProfileManager.ServerSettings?.ContainerCloseDistance ?? Constants.DEFAULT_CONTAINER_CLOSE_DISTANCE;

        /// <summary>True when the profile keeps containers open regardless of distance.</summary>
        public static bool KeepOpen => ProfileManager.CurrentProfile?.KeepContainersOpenOutOfRange == true;

        /// <summary>True when a ground container is beyond the configured close distance and should close.</summary>
        /// <param name="container">Container or corpse item.</param>
        /// <returns><c>true</c> when the container should close.</returns>
        public static bool ShouldClose(Item container) =>
            !KeepOpen && container != null && container.OnGround && container.Distance > Distance;
    }
}
