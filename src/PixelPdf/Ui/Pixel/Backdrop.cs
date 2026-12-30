namespace PixelPdf.Ui.Pixel;

/// <summary>A quiet view of the theme behind the panels and the shelf. Its tones are faint enough for muted text to be read on them.</summary>
static class Backdrop
{
    const int Scale = 4,
        Tallest = 52;

    public static Gtk.Widget New()
    {
        var area = Gtk.DrawingArea.New();
        area.ContentHeight = Tallest * Scale;
        area.Valign = Gtk.Align.End;
        area.CanTarget = false;
        area.SetDrawFunc((_, on, width, height) => Paint(on, Draw(Theme.Now, (width + Scale - 1) / Scale, height / Scale)));
        Theme.Changed += area.QueueDraw;
        return area;
    }

    static void Paint(Cairo.Context on, Surface art)
    {
        on.Antialias = Cairo.Antialias.None;
        for (var y = 0; y < art.Height; y++)
        for (int x = 0, end; x < art.Width; x = end)
        {
            var colour = art.Pixels[y * art.Width + x];
            for (end = x + 1; end < art.Width && art.Pixels[y * art.Width + end] == colour; )
                end++;
            if (colour == 0)
                continue;
            on.Colour(colour & 0xFFFFFF);
            on.Rectangle(x * Scale, y * Scale, (end - x) * Scale, Scale);
            on.Fill();
        }
    }

    static Surface Draw(Look look, int width, int height)
    {
        var on = new Surface(Math.Max(1, width), Math.Max(1, height));
        var (faint, soft) = (Surface.Rgb(look.Chip), Surface.Rgb(look.Line));
        var near = Surface.Blend(faint, soft, 0.5);
        if (look.Dark)
            City(on, near, Surface.Blend(near, Surface.Rgb(look.Bar), 0.12));
        else
        {
            Ridge(on, x => 34 + Math.Sin(x / 31.0) * 9.8 + Math.Sin(x / 13.0) * 4.2, faint);
            Ridge(on, x => 18 + Math.Sin((x + 60) / 31.0) * 7 + Math.Sin((x + 60) / 13.0) * 3, near);
        }
        return on;
    }

    static void Ridge(Surface on, Func<int, double> tall, uint colour)
    {
        for (var x = 0; x < on.Width; x++)
        {
            var height = Surface.Round(tall(x));
            on.Rect(x, on.Height - height, 1, height, colour);
        }
    }

    static void City(Surface on, uint wall, uint window)
    {
        const int Lowest = 12,
            Highest = 34;
        const double Lit = 0.35;
        var dice = new Dice(5);
        for (var x = 0; x < on.Width; )
        {
            var (wide, tall) = (8 + dice.Below(9), Lowest + dice.Below(Highest - Lowest));
            var top = on.Height - tall;
            on.Rect(x, top, wide - 1, tall, wall);
            if (dice.Next() < 0.3)
                on.Rect(x + (wide >> 1), top - 5, 1, 5, wall);
            for (var wx = x + 2; wx < x + wide - 2; wx += 3)
            for (var y = top + 3; y < on.Height - 2; y += 4)
                if (dice.Next() < Lit)
                    on.Rect(wx, y, 1, 2, window);
            x += wide;
        }
    }
}
