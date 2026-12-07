using ClassicUO.Game;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;

namespace ClassicUO.LegionScripting.ApiClasses;

/// <summary>
/// Represents a Python-accessible entity in the game world, such as a mobile or item.
/// Inherits basic spatial and visual data from <see cref="ApiGameObject"/>.
/// </summary>
public class ApiEntity : ApiGameObject
{
    /// <summary>
    /// The unique serial identifier of the entity.
    /// </summary>
    public readonly uint Serial;

    public string Name => GetEntity()?.Name ?? "";

    /// <summary>
    /// Initializes a new instance of the <see cref="ApiEntity"/> class from an <see cref="Entity"/>.
    /// </summary>
    /// <param name="entity">The entity to wrap.</param>
    /// <param name="api">
    /// The script API that created the wrapper, used to observe its stop signal while waiting on OPL
    /// data. Null for wrappers created outside a script (event args are bound when dispatched).
    /// </param>
    internal ApiEntity(Entity entity, LegionAPI api = null) : base(entity)
    {
        Api = api;

        if (entity == null) return; //Prevent crashes for invalid entities.

        Serial = entity.Serial;
        this.entity = entity;
    }

    /// <summary>
    /// Returns this wrapper if it is already bound to an API, otherwise a new wrapper of the same
    /// kind bound to <paramref name="api" />. Used to attach the receiving script to a shared event
    /// argument without mutating it for other scripts.
    /// </summary>
    /// <param name="api">The API the returned wrapper should belong to.</param>
    internal ApiEntity Bind(LegionAPI api)
    {
        if (Api != null || entity == null) return this;

        return entity switch
        {
            Mobile mobile => new ApiMobile(mobile, api),
            Item item => new ApiItem(item, api),
            _ => new ApiEntity(entity, api),
        };
    }

    /// <summary>
    /// Returns a readable string representation of the entity.
    /// Used when printing or converting the object to a string in Python scripts.
    /// </summary>
    public override string ToString() => $"<{__class__} Serial=0x{Serial:X8} Graphic=0x{Graphic:X4} Hue=0x{Hue:X4} Pos=({X},{Y},{Z})>";

    /// <summary>
    /// Determines whether this wrapper refers to the same in-world entity as <paramref name="other"/>.
    /// Comparison is by <see cref="Serial"/>, so independently created wrappers for the same entity are equal.
    /// </summary>
    /// <param name="other">The entity wrapper to compare against.</param>
    /// <returns><c>true</c> if both wrappers refer to the same serial; otherwise <c>false</c>.</returns>
    public bool Equals(ApiEntity other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;

        // Serial 0 means the backing entity is unavailable; distinct invalid wrappers are not the same object.
        return Serial != 0 && Serial == other.Serial;
    }

    /// <inheritdoc/>
    public override bool Equals(object obj) => obj is ApiEntity other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => (int)Serial;

    /// <summary>
    /// Compares two entity wrappers by <see cref="Serial"/>.
    /// </summary>
    /// <param name="left">The left wrapper.</param>
    /// <param name="right">The right wrapper.</param>
    /// <returns><c>true</c> if both refer to the same serial; otherwise <c>false</c>.</returns>
    public static bool operator ==(ApiEntity left, ApiEntity right) => left is null ? right is null : left.Equals(right);

    /// <summary>
    /// Compares two entity wrappers by <see cref="Serial"/>.
    /// </summary>
    /// <param name="left">The left wrapper.</param>
    /// <param name="right">The right wrapper.</param>
    /// <returns><c>true</c> if they refer to different serials; otherwise <c>false</c>.</returns>
    public static bool operator !=(ApiEntity left, ApiEntity right) => !(left == right);

    /// <summary>
    /// Implicitly converts a <see cref="ApiEntity"/> to its underlying <see cref="uint"/> serial.
    /// </summary>
    /// <param name="entity">The <see cref="ApiEntity"/> instance to convert.</param>
    /// <returns>The <see cref="Serial"/> value of the entity.</returns>
    public static implicit operator uint(ApiEntity entity)
    {
        if (entity == null) return 0;

        return entity.Serial;
    }

    /// <summary>
    /// The Python-visible class name of this object.
    /// Accessible in Python as <c>obj.__class__</c>.
    /// </summary>
    public override string __class__ => "ApiEntity";

    /// <summary>
    /// This will remove the item from the client, it will reappear if you leave the area and come back.
    /// This object will also no longer be available and may cause issues if you try to interact with it further.
    /// </summary>
    public void Destroy()
    {
        Entity e = GetEntity();

        if (e == null) return;

        MainThreadQueue.InvokeOnMainThread(() =>
        {
            if (World.Instance != null && e.Serial > 0)
            {
                if (SerialHelper.IsMobile(e))
                    World.Instance.RemoveMobile(e);
                else
                    World.Instance.RemoveItem(e);
            }
        });

        entity = null;
    }

    /// <summary>
    /// Attempts to target this entity. Only has any effect while the client is waiting for a target selection.
    /// </summary>
    public void Target()
    {
        Entity e = GetEntity();

        if (e == null) return;

        MainThreadQueue.InvokeOnMainThread(() => World.Instance?.TargetManager.Target(e.Serial));
    }

    /// <summary>
    /// Attempts to target the spot at an offset from this entity's position, resolving it the same way a
    /// click would: the topmost visible object there is targeted, whether that is an entity, a static/multi,
    /// or land. Only has any effect while the client is waiting for a target selection.
    /// </summary>
    /// <param name="xOffset">X offset from this entity's position, in tiles.</param>
    /// <param name="yOffset">Y offset from this entity's position, in tiles.</param>
    /// <param name="tilesOnly">When true (default), entities are ignored and only statics/multi or land are targeted.</param>
    public void TargetRel(int xOffset, int yOffset, bool tilesOnly = true)
    {
        Entity e = GetEntity();

        if (e == null) return;

        MainThreadQueue.InvokeOnMainThread(() =>
        {
            if (e.IsDestroyed || World.Instance?.TargetManager is not { } targetManager || !targetManager.IsTargeting || World.Instance.Map == null)
                return;

            ushort x = (ushort)(e.X + xOffset);
            ushort y = (ushort)(e.Y + yOffset);

            GameObject top = null;

            for (GameObject obj = World.Instance.Map.GetTile(x, y); obj != null; obj = obj.TNext)
            {
                if (obj.AlphaHue != 0 && obj is not GameEffect && (!tilesOnly || obj is not Entity))
                    top = obj;
            }

            switch (top)
            {
                case Entity ent:
                    targetManager.Target(ent.Serial);

                    break;

                case Land land:
                    targetManager.Target(0, land.X, land.Y, land.Z, land.TileData.IsWet);

                    break;

                case GameObject gameObject:
                    targetManager.Target(gameObject.Graphic, gameObject.X, gameObject.Y, gameObject.Z);

                    break;
            }
        });
    }

    protected Entity entity;
    private protected readonly LegionAPI Api;

    protected Entity GetEntity()
    {
        if (entity != null && !entity.IsDestroyed && entity.Serial == Serial) return entity;

        return MainThreadQueue.InvokeOnMainThread(() => ResolveCached(ref entity, Serial, static s => Client.Game.UO.World.Get(s)));
    }

    /// <summary>
    /// Returns the cached backing object if it still matches this wrapper's <see cref="Serial"/>
    /// and has not been destroyed; otherwise looks it up via <paramref name="lookup"/> and caches the result.
    /// Does not marshal to the main thread — callers that touch world state must wrap this appropriately.
    /// </summary>
    protected static T ResolveCached<T>(ref T cache, uint serial, System.Func<uint, T> lookup) where T : Entity
    {
        if (cache != null && !cache.IsDestroyed && cache.Serial == serial) return cache;

        return cache = lookup(serial);
    }

    /// <summary>
    /// Gets this entity's name and properties (tooltip text) as a single newline-joined string,
    /// optionally waiting for the object property list (OPL) to arrive from the server.
    /// </summary>
    /// <param name="wait">True to wait for the name and properties to be received.</param>
    /// <param name="timeout">Timeout in seconds while waiting.</param>
    /// <returns>Name and properties joined by a newline, or an empty string if unavailable.</returns>
    protected string GetNameAndProps(bool wait, int timeout)
        => NameAndPropsQuery.Get(
            Client.Game.UO.World,
            Serial,
            wait,
            timeout,
            Api?.AbortToken ?? default,
            Api?.LifecycleToken ?? default
        );
}
