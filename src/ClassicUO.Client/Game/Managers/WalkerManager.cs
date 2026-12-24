// SPDX-License-Identifier: BSD-2-Clause

using System;
using ClassicUO.Game.GameObjects;
using ClassicUO.Network;

namespace ClassicUO.Game.Managers
{
    public struct StepInfo
    {
        public byte Direction;
        public byte OldDirection;
        public byte Sequence;
        public bool Accepted;
        public bool Running;
        public bool NoRotation;
        public long Timer;
        public ushort X, Y;
        public sbyte Z;
    }

    public sealed class FastWalkStack
    {
        private readonly uint[] _keys = new uint[Constants.MAX_FAST_WALK_STACK_SIZE];

        public void SetValue(int index, uint value)
        {
            if (index >= 0 && index < Constants.MAX_FAST_WALK_STACK_SIZE)
            {
                _keys[index] = value;
            }
        }

        public void AddValue(uint value)
        {
            for (int i = 0; i < Constants.MAX_FAST_WALK_STACK_SIZE; i++)
            {
                if (_keys[i] == 0)
                {
                    _keys[i] = value;

                    break;
                }
            }
        }

        public uint GetValue()
        {
            for (int i = 0; i < Constants.MAX_FAST_WALK_STACK_SIZE; i++)
            {
                uint key = _keys[i];

                if (key != 0)
                {
                    _keys[i] = 0;

                    return key;
                }
            }

            return 0;
        }
    }

    public sealed class WalkerManager
    {
        private readonly PlayerMobile _player;

        public WalkerManager(PlayerMobile player)
        {
            _player = player;
        }


        public FastWalkStack FastWalkStack { get; } = new FastWalkStack();
        public ushort CurrentPlayerZ;
        public byte CurrentWalkSequence;
        public long LastStepRequestTime;
        public ushort NewPlayerZ;
        public bool ResendPacketResync;
        public readonly StepInfo[] StepInfos = new StepInfo[Constants.MAX_STEP_COUNT];
        public int StepsCount;
        public int UnacceptedPacketsCount;
        public bool WalkingFailed;
        public byte WalkSequence;
        public bool WantChangeCoordinates;

        public void DenyWalk(byte sequence, int x, int y, sbyte z)
        {
            _player.ClearSteps();

            Reset();

            if (x != -1)
            {
                _player.World.RangeSize.X = x;
                _player.World.RangeSize.Y = y;

                _player.SetInWorldTile((ushort) x, (ushort) y, z);
            }
        }

        public void ConfirmWalk(byte sequence)
        {
            if (UnacceptedPacketsCount != 0)
            {
                UnacceptedPacketsCount--;
            }

            int stepIndex = 0;

            for (int i = 0; i < StepsCount; i++)
            {
                if (StepInfos[i].Sequence == sequence)
                {
                    break;
                }

                stepIndex++;
            }

            bool isBadStep = stepIndex == StepsCount;


            if (!isBadStep)
            {
                if (stepIndex >= CurrentWalkSequence)
                {
                    StepInfos[stepIndex].Accepted = true;

                    _player.World.RangeSize.X = StepInfos[stepIndex].X;
                    _player.World.RangeSize.Y = StepInfos[stepIndex].Y;
                }
                else if (stepIndex == 0)
                {
                    _player.World.RangeSize.X = StepInfos[0].X;
                    _player.World.RangeSize.Y = StepInfos[0].Y;

                    // Use Array.Copy for more efficient struct copying
                    if (StepsCount > 1)
                    {
                        Array.Copy(StepInfos, 1, StepInfos, 0, StepsCount - 1);
                    }

                    StepsCount--;
                    CurrentWalkSequence--;
                }
                else
                {
                    isBadStep = true;
                }
            }

            if (isBadStep)
            {
                if (!ResendPacketResync)
                {
                    AsyncNetClient.Socket.Send_Resync();
                    ResendPacketResync = true;
                }

                WalkingFailed = true;
                StepsCount = 0;
                CurrentWalkSequence = 0;
                _player?.ClearSteps();
            }
        }

        /// <summary>
        /// Shifts every pending step by a world delta so the queue stays aligned with a moving boat.
        /// </summary>
        /// <param name="deltaX">Horizontal world delta.</param>
        /// <param name="deltaY">Vertical world delta.</param>
        /// <param name="deltaZ">Elevation delta.</param>
        public void MoveSteps(int deltaX, int deltaY, int deltaZ)
        {
            for (int i = 0; i < StepsCount; i++)
            {
                ref StepInfo info = ref StepInfos[i];
                info.X = (ushort)(info.X + deltaX);
                info.Y = (ushort)(info.Y + deltaY);
                info.Z = (sbyte)(info.Z + deltaZ);
            }
        }

        public void Reset()
        {
            UnacceptedPacketsCount = 0;
            StepsCount = 0;
            WalkSequence = 0;
            CurrentWalkSequence = 0;
            WalkingFailed = false;
            ResendPacketResync = false;
            LastStepRequestTime = 0;
        }
    }
}