#nullable enable

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Text;
using ClassicUO.Network.PacketHandlers;
using FluentAssertions;
using Xunit;

namespace ClassicUO.UnitTests.Network.PacketHandlers;

public class OplProcessorTests
{
    private const int NAME = 1050039;
    private const int CUSTOM_TEXT = 1042971;
    private const int UNKNOWN = 999;

    [Fact]
    public void Process_SplitsNameFromData()
    {
        OplResult result = Process((NAME, "Sword"), (CUSTOM_TEXT, "Blessed"), (1072789, "7"));

        result.Name.Should().Be("Sword");
        result.Data.Should().Be("Blessed\n7");
        result.NameCliloc.Should().Be(NAME);
        result.Clilocs.Should().Equal(NAME, CUSTOM_TEXT, 1072789);
        result.Weight.Should().Be(7);
    }

    [Fact]
    public void Process_FallsBackToWeightText() =>
        Process((NAME, "Sword"), (CUSTOM_TEXT, "Weight: 7.5 stones")).Weight.Should().Be(7.5);

    [Fact]
    public void Process_NameArgumentCliloc_WinsOverNameCliloc() =>
        Process((NAME, "5\t#1027026")).NameCliloc.Should().Be(1027026);

    [Fact]
    public void Process_RepeatedLine_KeepsLastPosition() =>
        Process((NAME, "Sword"), (CUSTOM_TEXT, "A"), (CUSTOM_TEXT, "B"), (CUSTOM_TEXT, "A")).Data.Should().Be("B\nA");

    [Fact]
    public void Process_UnknownCliloc_IsLeftOut() =>
        Process((UNKNOWN, "x"), (NAME, "Sword")).Clilocs.Should().Equal(NAME);

    [Fact]
    public void Process_EmptyList_HasNoClilocs() =>
        Process().Should().Be(new OplResult(string.Empty, string.Empty, 0, null, null));

    [Theory]
    [InlineData("50", "50")]
    [InlineData("51", "<basefont color=#FF0000>51</basefont>")]
    public void Process_StrengthRequirement_IsRedWhenUnmet(string required, string expected) =>
        Process((NAME, "Sword"), (1061170, required)).Data.Should().Be(expected);

    private static OplResult Process(params (int Cliloc, string Argument)[] entries)
    {
        var bytes = new List<byte>();
        byte[] number = new byte[4];

        foreach ((int cliloc, string argument) in entries)
        {
            byte[] text = Encoding.Unicode.GetBytes(argument);
            BinaryPrimitives.WriteInt32BigEndian(number, cliloc);
            bytes.AddRange(number);
            BinaryPrimitives.WriteUInt16BigEndian(number, (ushort)text.Length);
            bytes.AddRange(number.AsSpan(0, 2));
            bytes.AddRange(text);
        }

        bytes.AddRange(new byte[4]);

        return OplProcessor.Process(
            new OplRequest(bytes.ToArray(), ClassicUO.Utility.ClientVersion.CV_70180, 50),
            (cliloc, argument, _) => cliloc == UNKNOWN ? null : argument
        );
    }
}
