#nullable enable

using System;
using System.Threading;
using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;

namespace ClassicUO.LegionScripting;

/// <summary>
/// Reads an entity's name and properties (tooltip text) from the object property list, optionally
/// waiting for the server to deliver it. Shared by the serial-based and entity-based scripting APIs
/// so both honor the owning script's stop request while waiting.
/// </summary>
internal static class NameAndPropsQuery
{
    /// <summary>
    /// Gets the OPL name and properties for <paramref name="serial" />, joined by a newline.
    /// </summary>
    /// <param name="world">World whose entities and detached property cache are read.</param>
    /// <param name="serial">Serial of the entity to look up.</param>
    /// <param name="wait">True to wait for the OPL to arrive.</param>
    /// <param name="timeout">Maximum seconds to wait when <paramref name="wait" /> is true.</param>
    /// <param name="abortToken">Token that aborts the polling wait when the script must stop.</param>
    /// <param name="lifecycleToken">
    /// Token for the final cached read. It outlives <paramref name="abortToken" /> so reads still
    /// complete during the post-OnStop grace period.
    /// </param>
    /// <returns>Name and properties joined by a newline, or an empty string if unavailable.</returns>
    public static string Get(
        World world,
        uint serial,
        bool wait,
        int timeout,
        CancellationToken abortToken,
        CancellationToken lifecycleToken
    )
    {
        if (wait)
        {
            DateTime expire = DateTime.UtcNow.AddSeconds(timeout);

            while (!MainThreadQueue.InvokeOnMainThread(() => world.OPL.Contains(serial), abortToken)
                   && DateTime.UtcNow < expire
                   && !abortToken.IsCancellationRequested)
            {
                Thread.Sleep(100);
            }
        }

        // The final read is a cheap cache lookup, so it is gated by the lifecycle token rather than
        // the abort token; a cancelled lifecycle token returns default (null), seen as "no data".
        return MainThreadQueue.InvokeOnMainThread(
                   () =>
                   {
                       ItemProperty property = world.OPL.GetProperty(serial);

                       if (property != null)
                           return property.Name + "\n" + property.Data;

                       return string.Empty;
                   },
                   lifecycleToken
               ) ?? string.Empty;
    }
}
