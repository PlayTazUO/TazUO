using ClassicUO.Game;
using ClassicUO.Game.Managers;
using ClassicUO.Game.UI.Gumps;
using ClassicUO.IO;
using System;

namespace ClassicUO.Network.PacketHandlers;

internal static class BookData
{
    public static void Receive(World world, ref StackDataReader p)
    {
        if (!world.InGame)
            return;

        uint serial = p.ReadUInt32BE();
        ushort pageCnt = p.ReadUInt16BE();

        ModernBookGump gump = UIManager.GetGump<ModernBookGump>(serial);

        if (gump == null || gump.IsDisposed)
            return;

        var pages = ReadBookPages(ref p, pageCnt, gump.BookPageCount, ModernBookGump.IsNewBook);
        if (pages == null)
        {
            return;
        }
        foreach (var page in pages)
        {
            gump.Receive(page.Index, page.Rows);
        }
        gump.RefreshPages();
    }

    internal static (int Index, string[] Rows)[] ReadBookPages(
        ref StackDataReader p, int pageCnt, int total, bool unicode)
    {
        if (pageCnt > total || pageCnt > p.Remaining / 4)
        {
            return null;
        }

        var pages = new (int Index, string[] Rows)[pageCnt];
        for (int i = 0; i < pageCnt; i++)
        {
            if (p.Remaining < 4)
            {
                return null;
            }
            int page = p.ReadUInt16BE() - 1;
            int count = p.ReadUInt16BE();
            if ((uint)page >= total || count > BookPages.MaxRows || count > p.Remaining)
            {
                return null;
            }
            var rows = new string[count];
            for (int line = 0; line < count; line++)
            {
                if (p.Buffer.Slice(p.Position).IndexOf((byte)0) < 0)
                {
                    return null;
                }
                rows[line] = unicode ? p.ReadUTF8(true) : p.ReadASCII();
            }
            pages[i] = (page, rows);
        }

        return pages;
    }
}
