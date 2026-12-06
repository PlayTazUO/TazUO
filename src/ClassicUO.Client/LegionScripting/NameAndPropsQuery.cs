#nullable enable

using System;
using System.Threading;
using ClassicUO.Game;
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
    /// <param name="world">World whose OPL cache is read.</param>
    /// <param name="serial">Serial of the entity to look up.</param>
    /// <param name="wait">True to wait for the OPL to arrive.</param>
    /// <param name="timeout">Maximum seconds to wait when <paramref name="wait" /> is true.</param>
    /// <param name="abortToken">Token that aborts the wait when the script must stop.</param>
    /// <returns>Name and properties joined by a newline, or an empty string if unavailable.</returns>
    public static string Get(World world, uint serial, bool wait, int timeout, CancellationToken abortToken)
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

        // A cancelled token makes the invoke return default (null), which callers see as "no data".
        return MainThreadQueue.InvokeOnMainThread(
                   () =>
                   {
                       if (world.OPL.TryGetNameAndData(serial, out string name, out string data))
                           return name + "\n" + data;

                       return string.Empty;
                   },
                   abortToken
               ) ?? string.Empty;
    }
}
