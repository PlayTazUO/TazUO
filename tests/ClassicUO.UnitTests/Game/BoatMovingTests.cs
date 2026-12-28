#nullable enable

using ClassicUO.Game;
using ClassicUO.Game.Data;
using ClassicUO.Game.GameObjects;
using ClassicUO.Game.Managers;
using ClassicUO.UnitTests.Fixtures;
using Microsoft.Xna.Framework;
using Xunit;

namespace ClassicUO.UnitTests.Game
{
    [Collection(WorldStateCollection.Name)]
    public class BoatMovingTests
    {
        public BoatMovingTests()
        {
            Client.UnitTestingActive = true;
        }

        [Fact]
        public void SetBoatOffset_PreservesWalkOffset()
        {
            var world = new World();

            try
            {
                var mobile = new Mobile(world, 0x01) { Offset = new Vector3(5, 0, 0) };

                mobile.SetBoatOffset(new Vector3(0, 11, 0));

                Assert.Equal(new Vector3(5, 11, 0), mobile.Offset);
                Assert.Equal(new Vector3(0, 11, 0), mobile.BoatOffset);

                mobile.SetBoatOffset(Vector3.Zero);

                Assert.Equal(new Vector3(5, 0, 0), mobile.Offset);
            }
            finally
            {
                world.DurabilityManager.Dispose();
                world.Clear();
            }
        }

        [Fact]
        public void MoveWithBoat_ShiftsStepsAndWorldTileWithoutLosingWalkOffset()
        {
            var world = new World();

            try
            {
                var mobile = new Mobile(world, 0x01) { X = 100, Y = 200, Z = 5 };
                mobile.Offset = new Vector3(2, 3, 4);
                mobile.SetBoatOffset(new Vector3(0, 11, 0));
                mobile.Steps.AddToBack
                (
                    new Mobile.Step
                    {
                        X = 101,
                        Y = 200,
                        Z = 5,
                        Direction = (byte)Direction.East
                    }
                );

                mobile.MoveWithBoat(10, -5, 1);

                Assert.Equal(new Vector3(2, 3, 4), mobile.Offset);
                Assert.Equal(Vector3.Zero, mobile.BoatOffset);
                Assert.Equal(110, mobile.X);
                Assert.Equal(195, mobile.Y);
                Assert.Equal(6, mobile.Z);

                Mobile.Step step = mobile.Steps[0];
                Assert.Equal(111, step.X);
                Assert.Equal(195, step.Y);
                Assert.Equal(6, step.Z);
            }
            finally
            {
                world.DurabilityManager.Dispose();
                world.Clear();
            }
        }

        [Fact]
        public void WalkerMoveSteps_ShiftsOnlyPendingSteps()
        {
            var walker = new WalkerManager(null!)
            {
                StepsCount = 2
            };

            walker.StepInfos[0] = new StepInfo { X = 100, Y = 200, Z = 5, Sequence = 1, Accepted = true };
            walker.StepInfos[1] = new StepInfo { X = 101, Y = 200, Z = 5, Sequence = 2 };
            walker.StepInfos[2] = new StepInfo { X = 999, Y = 999, Z = 9, Sequence = 3 };

            walker.MoveSteps(10, -5, 1);

            Assert.Equal(110, walker.StepInfos[0].X);
            Assert.Equal(195, walker.StepInfos[0].Y);
            Assert.Equal(6, walker.StepInfos[0].Z);
            Assert.Equal(111, walker.StepInfos[1].X);
            Assert.Equal(195, walker.StepInfos[1].Y);
            Assert.Equal(6, walker.StepInfos[1].Z);
            Assert.Equal(999, walker.StepInfos[2].X);
            Assert.Equal(999, walker.StepInfos[2].Y);
            Assert.Equal(9, walker.StepInfos[2].Z);
        }

        [Fact]
        public void ToPositionOnScreen_MapsServerPositionIntoDisplayedBoatFrame()
        {
            var world = new World();

            try
            {
                const uint boatSerial = 0x40000001;
                const uint mobileSerial = 0x02;

                world.Items[boatSerial] = new Item(world)
                {
                    Serial = boatSerial,
                    X = 10,
                    Y = 10,
                    Z = 0
                };

                BoatMovingManager boats = world.BoatMovingManager;
                boats.AddStep(boatSerial, 3, Direction.East, Direction.East, 11, 10, 0);
                boats.PushItemToList(boatSerial, mobileSerial, 2, 0, 0);

                ushort x = 9;
                ushort y = 10;
                sbyte z = 0;

                boats.ToPositionOnScreen(mobileSerial, ref x, ref y, ref z);

                Assert.Equal(8, x);
                Assert.Equal(10, y);
                Assert.Equal(0, z);
            }
            finally
            {
                world.DurabilityManager.Dispose();
                world.Items.Clear();
                world.Clear();
            }
        }

        [Fact]
        public void EndEntityUpdate_ConvertsDetachedPassengerOutOfBoatFrame()
        {
            var world = new World();

            try
            {
                const uint boatSerial = 0x40000001;
                const uint mobileSerial = 0x02;

                world.Items[boatSerial] = new Item(world)
                {
                    Serial = boatSerial,
                    X = 100,
                    Y = 100,
                    Z = 0
                };

                var mobile = new Mobile(world, mobileSerial)
                {
                    X = 103,
                    Y = 100,
                    Z = 0
                };
                world.Mobiles[mobileSerial] = mobile;
                mobile.Steps.AddToBack
                (
                    new Mobile.Step
                    {
                        X = 104,
                        Y = 100,
                        Z = 0,
                        Direction = (byte)Direction.East
                    }
                );

                BoatMovingManager boats = world.BoatMovingManager;
                boats.AddStep(boatSerial, 3, Direction.East, Direction.East, 101, 100, 0);
                boats.BeginEntityUpdate(boatSerial);
                boats.PushItemToList(boatSerial, mobileSerial, 2, 0, 0);
                boats.EndEntityUpdate(boatSerial);

                boats.AddStep(boatSerial, 3, Direction.East, Direction.East, 101, 100, 0);
                boats.BeginEntityUpdate(boatSerial);
                boats.EndEntityUpdate(boatSerial);

                Assert.Equal(104, mobile.X);
                Assert.Equal(105, mobile.Steps[0].X);
                Assert.Equal(Vector3.Zero, mobile.BoatOffset);
            }
            finally
            {
                world.Mobiles.Clear();
                world.DurabilityManager.Dispose();
                world.Items.Clear();
                world.Clear();
            }
        }

        [Fact]
        public void RemoveEntity_StopsStaleBoatConversion()
        {
            var world = new World();

            try
            {
                const uint boatSerial = 0x40000001;
                const uint mobileSerial = 0x02;

                world.Items[boatSerial] = new Item(world)
                {
                    Serial = boatSerial,
                    X = 10,
                    Y = 10,
                    Z = 0
                };

                BoatMovingManager boats = world.BoatMovingManager;
                boats.AddStep(boatSerial, 3, Direction.East, Direction.East, 11, 10, 0);
                boats.PushItemToList(boatSerial, mobileSerial, 2, 0, 0);
                boats.RemoveEntity(mobileSerial);

                ushort x = 9;
                ushort y = 10;
                sbyte z = 0;

                boats.ToPositionOnScreen(mobileSerial, ref x, ref y, ref z);

                Assert.Equal(9, x);
                Assert.Equal(10, y);
                Assert.Equal(0, z);
            }
            finally
            {
                world.DurabilityManager.Dispose();
                world.Items.Clear();
                world.Clear();
            }
        }

        [Theory]
        [InlineData(21, 10, false)]
        [InlineData(9, 10, true)]
        public void DetachIfMoved_KeepsPassengerOnlyOnItsOwnDeckTile(int serverX, int serverY, bool staysOnBoat)
        {
            var world = new World();

            try
            {
                const uint boatSerial = 0x40000001;
                const uint mobileSerial = 0x02;

                world.Items[boatSerial] = new Item(world)
                {
                    Serial = boatSerial,
                    X = 10,
                    Y = 10,
                    Z = 0
                };

                BoatMovingManager boats = world.BoatMovingManager;
                boats.AddStep(boatSerial, 3, Direction.East, Direction.East, 11, 10, 0);
                boats.PushItemToList(boatSerial, mobileSerial, 2, 0, 0);
                boats.DetachIfMoved(mobileSerial, (ushort)serverX, (ushort)serverY, 0);

                ushort x = 9;
                ushort y = 10;
                sbyte z = 0;

                boats.ToPositionOnScreen(mobileSerial, ref x, ref y, ref z);

                // A tracked passenger is converted to the boat as displayed (one tile behind).
                Assert.Equal(staysOnBoat ? 8 : 9, x);
            }
            finally
            {
                world.DurabilityManager.Dispose();
                world.Items.Clear();
                world.Clear();
            }
        }

        [Fact]
        public void EndEntityUpdate_ClearsBoatOffsetForPassengerThatLeft()
        {
            var world = new World();

            try
            {
                const uint boatSerial = 0x40000001;
                const uint stayingSerial = 0x01;
                const uint leavingSerial = 0x02;

                world.Items[boatSerial] = new Item(world) { Serial = boatSerial };
                var staying = new Mobile(world, stayingSerial);
                var leaving = new Mobile(world, leavingSerial);
                world.Mobiles[stayingSerial] = staying;
                world.Mobiles[leavingSerial] = leaving;
                staying.SetBoatOffset(new Vector3(0, 11, 0));
                leaving.SetBoatOffset(new Vector3(0, 11, 0));

                BoatMovingManager boats = world.BoatMovingManager;
                boats.PushItemToList(boatSerial, stayingSerial, 0, 0, 0);
                boats.PushItemToList(boatSerial, leavingSerial, 0, 0, 0);

                boats.BeginEntityUpdate(boatSerial);
                boats.PushItemToList(boatSerial, stayingSerial, 0, 0, 0);
                boats.EndEntityUpdate(boatSerial);

                Assert.Equal(new Vector3(0, 11, 0), staying.BoatOffset);
                Assert.Equal(Vector3.Zero, leaving.BoatOffset);
                Assert.Equal(Vector3.Zero, leaving.Offset);
            }
            finally
            {
                world.Mobiles.Clear();
                world.DurabilityManager.Dispose();
                world.Items.Clear();
                world.Clear();
            }
        }
    }
}
