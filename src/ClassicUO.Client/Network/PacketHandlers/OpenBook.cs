using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.IO;

namespace ClassicUO.Network.PacketHandlers;

internal static class OpenBook
{
    public static void Receive(World world, ref StackDataReader p)
    {
        uint serial = p.ReadUInt32BE();
        bool oldpacket = p[0] == 0x93;
        bool editable = p.ReadBool();

        if (!oldpacket)
            editable = p.ReadBool();
        else
            p.Skip(1);

        int count = p.ReadUInt16BE();
        // Sphere can send just the cover of an empty read-only book.
        if (count > 1024)
        {
            return;
        }
        if (!ReadBookFields(ref p, oldpacket, out string title, out string author))
        {
            return;
        }
        var book = UIManager.GetGump<ModernBookGump>(serial);
        if (book == null || book.IsDisposed)
        {
            book = new ModernBookGump(world, serial, (ushort)count, title, author, editable, oldpacket)
            {
                X = 100,
                Y = 100
            };
            UIManager.Add(book);
            book.RequestVisiblePages();
        }
        else
        {
            book.RefreshHeader(count, title, author, editable, oldpacket);
            book.SetInScreen();
            book.BringOnTop();
        }
    }

    internal static bool ReadBookFields(ref StackDataReader p, bool legacy, out string title, out string author)
    {
        title = author = string.Empty;
        if (p.Remaining < (legacy ? 90 : 4))
        {
            return false;
        }
        int titleLength = legacy ? 60 : p.ReadUInt16BE();
        if (p.Remaining < titleLength + (legacy ? 30 : 2))
        {
            return false;
        }
        title = p.ReadUTF8(titleLength, true);
        int authorLength = legacy ? 30 : p.ReadUInt16BE();
        if (p.Remaining < authorLength)
        {
            return false;
        }
        author = p.ReadUTF8(authorLength, true);
        return true;
    }
}
