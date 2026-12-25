// SPDX-License-Identifier: BSD-2-Clause

using System;
using System.Collections.Generic;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Network;
using ClassicUO.Utility.Collections;
using Microsoft.Xna.Framework;

namespace ClassicUO.Game.Managers
{
    public sealed class BoatMovingManager
    {
        private const int SLOW_INTERVAL = 1000;
        private const int NORMAL_INTERVAL = 500;
        private const int FAST_INTERVAL = 250;


        private readonly Dictionary<uint, Deque<BoatStep>> _steps = new Dictionary<uint, Deque<BoatStep>>();
        private readonly List<uint> _toRemove = new List<uint>();
        private readonly Dictionary<uint, FastList<ItemInside>> _items = new Dictionary<uint, FastList<ItemInside>>();
        private readonly Dictionary<uint, uint> _boatByEntity = new Dictionary<uint, uint>();
        private readonly Dictionary<uint, BoatTarget> _lastSnapshotTarget = new Dictionary<uint, BoatTarget>();

        private uint _timePacket;
        private readonly World _world;

        public BoatMovingManager(World world)
        {
            _world = world;
        }


        private int GetVelocity(byte speed)
        {
            switch (speed)
            {
                case 0x02: return SLOW_INTERVAL;

                default:
                case 0x03: return NORMAL_INTERVAL;

                case 0x04: return FAST_INTERVAL;

                case > 0x04: return speed * 10;
            }
        }

        public void MoveRequest(Direction direciton, byte speed)
        {
            AsyncNetClient.Socket.Send_MultiBoatMoveRequest(_world.Player, direciton, speed);
            _timePacket = Time.Ticks;
        }


        public void AddStep
        (
            uint serial,
            byte speed,
            Direction movingDir,
            Direction facingDir,
            ushort x,
            ushort y,
            sbyte z
        )
        {
            Item item = _world.Items.Get(serial);

            if (item == null || item.IsDestroyed)
            {
                return;
            }

            if (!_steps.TryGetValue(serial, out Deque<BoatStep> deque))
            {
                deque = new Deque<BoatStep>();
                _steps[serial] = deque;
            }

            BoatTarget previousTarget;

            if (deque.Count == 0)
            {
                previousTarget = new BoatTarget { X = item.X, Y = item.Y, Z = item.Z };
            }
            else
            {
                ref BoatStep previous = ref deque.Back();
                previousTarget = new BoatTarget { X = previous.X, Y = previous.Y, Z = previous.Z };
            }

            _lastSnapshotTarget[serial] = previousTarget;

            bool empty = deque.Count == 0;

            while (deque.Count > 5)
            {
                deque.RemoveFromFront();
            }

            //deque.Clear();


            //GetEndPosition(
            //    item,
            //    deque,
            //    out ushort currX,
            //    out ushort currY,
            //    out sbyte currZ,
            //    out Direction endDir);

            //if (currX == x && currY == y && currZ == z && endDir == movingDir)
            //{
            //    return;
            //}

            if (empty)
            {
                item.LastStepTime = Time.Ticks;
            }

            //Direction moveDir = DirectionHelper.CalculateDirection(currX, currY, x, y);

            var step = new BoatStep();
            step.Serial = serial;
            step.TimeDiff = _timePacket == 0 || empty ? GetVelocity(speed) : (int) (Time.Ticks - _timePacket);

            step.Speed = speed;
            step.X = x;
            step.Y = y;
            step.Z = z;
            step.MovingDir = movingDir;
            deque.AddToBack(step);

            _timePacket = Time.Ticks;
            Console.WriteLine("CURRENT PACKET TIME: {0}", _timePacket);
        }

        public void ClearSteps(uint serial)
        {
            if (_steps.TryGetValue(serial, out Deque<BoatStep> deque) && deque.Count != 0)
            {
                Item multiItem = _world.Items.Get(serial);

                if (multiItem != null)
                {
                    multiItem.Offset.X = 0;
                    multiItem.Offset.Y = 0;
                    multiItem.Offset.Z = 0;
                }

                if (_items.TryGetValue(serial, out FastList<ItemInside> list))
                {
                    for (int i = 0; i < list.Length; i++)
                    {
                        ref ItemInside it = ref list.Buffer[i];
                        DetachEntity(it.Serial, serial, _world.Get(it.Serial), true);
                    }

                    list.Clear();
                }

                deque.Clear();
                _lastSnapshotTarget.Remove(serial);
            }
        }

        /// <summary>
        /// Removes all tracked passengers from a boat and clears their boat offsets.
        /// </summary>
        /// <param name="serial">Boat multi serial.</param>
        public void ClearEntities(uint serial)
        {
            if (!_items.Remove(serial, out FastList<ItemInside> list))
            {
                return;
            }

            for (int i = 0; i < list.Length; i++)
            {
                ref ItemInside it = ref list.Buffer[i];
                DetachEntity(it.Serial, serial, _world.Get(it.Serial), true);
            }

            _lastSnapshotTarget.Remove(serial);
        }

        /// <summary>
        /// Removes an entity's boat association when it leaves the world.
        /// </summary>
        /// <param name="serial">Entity serial to detach.</param>
        public void RemoveEntity(uint serial)
        {
            if (!_boatByEntity.Remove(serial, out uint boatSerial))
            {
                return;
            }

            RemoveEntityFromList(boatSerial, serial);
        }

        /// <summary>
        /// Detaches a passenger when the server places it anywhere but on its own deck tile, so a boat step
        /// that is still playing can't pull it back to its old spot on deck. The next boat packet attaches it
        /// again if it is still on board.
        /// </summary>
        /// <param name="serial">Passenger serial.</param>
        /// <param name="x">Horizontal position sent by the server.</param>
        /// <param name="y">Vertical position sent by the server.</param>
        /// <param name="z">Elevation sent by the server.</param>
        public void DetachIfMoved(uint serial, ushort x, ushort y, sbyte z)
        {
            if (!_boatByEntity.TryGetValue(serial, out uint boatSerial))
            {
                return;
            }

            Item boat = _world.Items.Get(boatSerial);

            if (boat != null && _items.TryGetValue(boatSerial, out FastList<ItemInside> list))
            {
                ushort boatX = boat.X;
                ushort boatY = boat.Y;
                sbyte boatZ = boat.Z;

                if (_steps.TryGetValue(boatSerial, out Deque<BoatStep> deque))
                {
                    GetEndPosition(boat, deque, out boatX, out boatY, out boatZ, out _);
                }

                for (int i = 0; i < list.Length; i++)
                {
                    ref ItemInside it = ref list.Buffer[i];

                    if (it.Serial == serial)
                    {
                        if (boatX - it.X == x && boatY - it.Y == y && boatZ - it.Z == z)
                        {
                            return;
                        }

                        break;
                    }
                }
            }

            RemoveEntity(serial);
        }

        /// <summary>
        /// Marks every tracked passenger of a boat as unseen before a new boat packet refreshes them.
        /// </summary>
        /// <param name="serial">Boat multi serial.</param>
        public void BeginEntityUpdate(uint serial)
        {
            if (!_items.TryGetValue(serial, out FastList<ItemInside> list))
            {
                return;
            }

            for (int i = 0; i < list.Length; i++)
            {
                list.Buffer[i].Seen = false;
            }
        }

        /// <summary>
        /// Drops passengers that were not present in the latest boat packet and clears their boat offsets.
        /// </summary>
        /// <param name="serial">Boat multi serial.</param>
        public void EndEntityUpdate(uint serial)
        {
            if (!_items.TryGetValue(serial, out FastList<ItemInside> list))
            {
                return;
            }

            int writeIndex = 0;

            for (int i = 0; i < list.Length; i++)
            {
                ref ItemInside it = ref list.Buffer[i];

                if (it.Seen)
                {
                    if (writeIndex != i)
                    {
                        list.Buffer[writeIndex] = it;
                    }

                    writeIndex++;
                }
                else
                {
                    DetachEntity(it.Serial, serial, _world.Get(it.Serial), true);
                }
            }

            list.Length = writeIndex;
        }

        /// <summary>
        /// Recomputes the stored deck offset for a mobile after its own tile changed.
        /// </summary>
        /// <param name="mobile">Mobile whose deck offset should be refreshed.</param>
        public void RefreshDeckOffset(Mobile mobile)
        {
            if (!_boatByEntity.TryGetValue(mobile.Serial, out uint boatSerial)
                || !_items.TryGetValue(boatSerial, out FastList<ItemInside> list))
            {
                return;
            }

            Item boat = _world.Items.Get(boatSerial);

            if (boat == null)
            {
                return;
            }

            for (int i = 0; i < list.Length; i++)
            {
                ref ItemInside it = ref list.Buffer[i];

                if (it.Serial != mobile.Serial)
                {
                    continue;
                }

                it.X = boat.X - mobile.X;
                it.Y = boat.Y - mobile.Y;
                it.Z = boat.Z - mobile.Z;

                return;
            }
        }

        /// <summary>
        /// Converts a server world position for a mobile on a boat to the matching position on the boat
        /// as it is currently displayed, which can trail the server during smooth movement.
        /// </summary>
        /// <param name="mobileSerial">Mobile whose position is being converted.</param>
        /// <param name="x">Server horizontal position; replaced with the on-screen boat-frame position.</param>
        /// <param name="y">Server vertical position; replaced with the on-screen boat-frame position.</param>
        /// <param name="z">Server elevation; replaced with the on-screen boat-frame elevation.</param>
        public void ToPositionOnScreen(uint mobileSerial, ref ushort x, ref ushort y, ref sbyte z)
        {
            if (!_boatByEntity.TryGetValue(mobileSerial, out uint boatSerial)
                || !_items.TryGetValue(boatSerial, out FastList<ItemInside> list))
            {
                return;
            }

            Item boat = _world.Items.Get(boatSerial);

            if (boat == null)
            {
                return;
            }

            int index = -1;

            for (int i = 0; i < list.Length; i++)
            {
                if (list.Buffer[i].Serial == mobileSerial)
                {
                    index = i;

                    break;
                }
            }

            if (index < 0)
            {
                return;
            }

            ushort boatX;
            ushort boatY;
            sbyte boatZ;

            if (_steps.TryGetValue(boatSerial, out Deque<BoatStep> deque))
            {
                GetEndPosition(boat, deque, out boatX, out boatY, out boatZ, out _);
            }
            else
            {
                boatX = boat.X;
                boatY = boat.Y;
                boatZ = boat.Z;
            }

            ref ItemInside it = ref list.Buffer[index];
            it.X = boatX - x;
            it.Y = boatY - y;
            it.Z = boatZ - z;

            x = (ushort)(x - (boatX - boat.X));
            y = (ushort)(y - (boatY - boat.Y));
            z = (sbyte)(z - (boatZ - boat.Z));
        }


        public void PushItemToList(uint serial, uint objSerial, int x, int y, int z)
        {
            if (_boatByEntity.TryGetValue(objSerial, out uint previousBoat) && previousBoat != serial)
            {
                DetachEntity(objSerial, previousBoat, _world.Get(objSerial), true);
                RemoveEntityFromList(previousBoat, objSerial);
            }

            if (!_items.TryGetValue(serial, out FastList<ItemInside> list))
            {
                list = new FastList<ItemInside>();

                _items[serial] = list;
            }

            for (int i = 0; i < list.Length; i++)
            {
                ref ItemInside item = ref list.Buffer[i];

                if (!SerialHelper.IsValid(item.Serial))
                {
                    break;
                }

                if (item.Serial == objSerial)
                {
                    item.X = x;
                    item.Y = y;
                    item.Z = z;
                    item.Seen = true;
                    _boatByEntity[objSerial] = serial;

                    return;
                }
            }

            list.Add
            (
                new ItemInside
                {
                    Serial = objSerial,
                    X = x,
                    Y = y,
                    Z = z,
                    Seen = true
                }
            );

            _boatByEntity[objSerial] = serial;
        }

        public void Update()
        {
            foreach (Deque<BoatStep> deques in _steps.Values)
            {
                while (deques.Count != 0)
                {
                    ref BoatStep step = ref deques.Front();

                    Item item = _world.Items.Get(step.Serial);

                    if (item == null || item.IsDestroyed)
                    {
                        _toRemove.Add(step.Serial);

                        break;
                    }

                    bool drift = step.MovingDir != step.FacingDir;
                    int maxDelay = step.TimeDiff /*- (int) Client.Game.FrameDelay[1]*/;

                    int delay = (int) Time.Ticks - (int) item.LastStepTime;
                    bool removeStep = delay >= maxDelay;
                    bool directionChange = false;


                    if ( /*step.FacingDir == step.MovingDir &&*/
                        item.X != step.X || item.Y != step.Y)
                    {
                        if (maxDelay != 0)
                        {
                            float steps = maxDelay / (float) Constants.CHARACTER_ANIMATION_DELAY;
                            float x = delay / (float) Constants.CHARACTER_ANIMATION_DELAY;
                            float y = x;
                            item.Offset.Z = (sbyte) ((step.Z - item.Z) * x * (4.0f / steps));
                            MovementSpeed.GetPixelOffset((byte) step.MovingDir, ref x, ref y, steps);
                            item.Offset.X = (sbyte) x;
                            item.Offset.Y = (sbyte) y;
                        }
                    }
                    else
                    {
                        directionChange = true;
                        removeStep = true;
                    }

                    //item.BoatDirection = step.MovingDir;

                    _world.HouseManager.TryGetHouse(item, out House house);

                    if (removeStep)
                    {
                        int deltaX = step.X - item.X;
                        int deltaY = step.Y - item.Y;
                        int deltaZ = step.Z - item.Z;

                        item.X = step.X;
                        item.Y = step.Y;
                        item.Z = step.Z;
                        item.UpdateScreenPosition();

                        item.Offset.X = 0;
                        item.Offset.Y = 0;
                        item.Offset.Z = 0;

                        deques.RemoveFromFront();


                        if (item.TNext != null || item.TPrevious != null)
                        {
                            item.AddToTile();
                        }

                        house?.Generate(true, true, true);

                        UpdateEntitiesInside
                        (
                            item,
                            removeStep,
                            step.X,
                            step.Y,
                            step.Z,
                            step.MovingDir,
                            deltaX,
                            deltaY,
                            deltaZ
                        );

                        item.LastStepTime = Time.Ticks;
                    }
                    else
                    {
                        if (house != null)
                        {
                            foreach (Multi c in house.Components)
                            {
                                c.Offset = item.Offset;
                            }
                        }

                        UpdateEntitiesInside
                        (
                            item,
                            removeStep,
                            item.X,
                            item.Y,
                            item.Z,
                            step.MovingDir
                        );
                    }

                    if (!directionChange)
                    {
                        break;
                    }
                }
            }


            if (_toRemove.Count != 0)
            {
                for (int i = 0; i < _toRemove.Count; i++)
                {
                    _steps.Remove(_toRemove[i]);
                    _lastSnapshotTarget.Remove(_toRemove[i]);
                    ClearEntities(_toRemove[i]);
                }

                _toRemove.Clear();
            }
        }

        private void UpdateEntitiesInside
        (
            uint serial,
            bool removeStep,
            int x,
            int y,
            int z,
            Direction direction,
            int deltaX = 0,
            int deltaY = 0,
            int deltaZ = 0
        )
        {
            if (_items.TryGetValue(serial, out FastList<ItemInside> list))
            {
                Item item = _world.Items.Get(serial);

                for (int i = 0; i < list.Length; i++)
                {
                    ref ItemInside it = ref list.Buffer[i];

                    //if (!SerialHelper.IsValid(it.Serial))
                    //    break;

                    if (!_boatByEntity.TryGetValue(it.Serial, out uint mappedBoat) || mappedBoat != serial)
                    {
                        continue;
                    }

                    Entity entity = _world.Get(it.Serial);

                    if (entity == null || entity.IsDestroyed)
                    {
                        continue;
                    }

                    var mobile = entity as Mobile;

                    //entity.BoatDirection = direction;

                    if (removeStep)
                    {
                        if (mobile != null && mobile.WalkedRecently)
                        {
                            mobile.MoveWithBoat(deltaX, deltaY, deltaZ);

                            continue;
                        }

                        entity.X = (ushort) (x - it.X);
                        entity.Y = (ushort) (y - it.Y);
                        entity.Z = (sbyte) (z - it.Z);
                        entity.UpdateScreenPosition();

                        if (mobile != null)
                        {
                            mobile.SetBoatOffset(Vector3.Zero);
                            mobile.Offset = Vector3.Zero;
                        }
                        else
                        {
                            entity.Offset = Vector3.Zero;
                        }

                        if (entity.TPrevious != null || entity.TNext != null)
                        {
                            entity.AddToTile();
                        }
                    }
                    else
                    {
                        if (item != null)
                        {
                            if (mobile != null)
                            {
                                mobile.SetBoatOffset(item.Offset);
                            }
                            else
                            {
                                entity.Offset = item.Offset;
                            }
                        }
                    }
                }
            }
        }

        private void DetachEntity(uint entitySerial, uint boatSerial, Entity entity, bool convertFrame = false)
        {
            if (_boatByEntity.TryGetValue(entitySerial, out uint mappedBoat) && mappedBoat != boatSerial)
            {
                return;
            }

            _boatByEntity.Remove(entitySerial);

            if (entity == null)
            {
                return;
            }

            int deltaX = 0;
            int deltaY = 0;
            int deltaZ = 0;

            if (
                convertFrame
                && _world.Items.Get(boatSerial) is Item boat
                && _lastSnapshotTarget.TryGetValue(boatSerial, out BoatTarget frame)
            )
            {
                deltaX = frame.X - boat.X;
                deltaY = frame.Y - boat.Y;
                deltaZ = frame.Z - boat.Z;
            }

            if (entity is Mobile mobile)
            {
                if (deltaX != 0 || deltaY != 0 || deltaZ != 0)
                {
                    mobile.MoveWithBoat(deltaX, deltaY, deltaZ);
                }
                else
                {
                    mobile.SetBoatOffset(Vector3.Zero);
                }
            }
            else
            {
                if (deltaX != 0 || deltaY != 0 || deltaZ != 0)
                {
                    entity.X = (ushort)(entity.X + deltaX);
                    entity.Y = (ushort)(entity.Y + deltaY);
                    entity.Z = (sbyte)(entity.Z + deltaZ);
                    entity.UpdateScreenPosition();

                    if (entity.TPrevious != null || entity.TNext != null)
                    {
                        entity.AddToTile();
                    }
                }

                entity.Offset = Vector3.Zero;
            }
        }

        private void RemoveEntityFromList(uint boatSerial, uint entitySerial)
        {
            if (!_items.TryGetValue(boatSerial, out FastList<ItemInside> list))
            {
                return;
            }

            for (int i = 0; i < list.Length; i++)
            {
                if (list.Buffer[i].Serial == entitySerial)
                {
                    list.RemoveAtWithSwap(i);

                    return;
                }
            }
        }

        private void GetEndPosition
        (
            Item item,
            Deque<BoatStep> deque,
            out ushort x,
            out ushort y,
            out sbyte z,
            out Direction dir
        )
        {
            if (deque.Count == 0)
            {
                x = item.X;
                y = item.Y;
                z = item.Z;
                dir = item.Direction & Direction.Up;
                dir &= Direction.Running;
            }
            else
            {
                ref BoatStep s = ref deque.Back();
                x = s.X;
                y = s.Y;
                z = s.Z;
                dir = s.MovingDir;
            }
        }

        private struct BoatStep
        {
            public uint Serial;
            public int TimeDiff;
            public ushort X, Y;
            public sbyte Z;
            public byte Speed;
            public Direction MovingDir, FacingDir;
        }

        private struct ItemInside
        {
            public uint Serial;
            public int X, Y, Z;
            public bool Seen;
        }

        private struct BoatTarget
        {
            public ushort X, Y;
            public sbyte Z;
        }
    }
}
