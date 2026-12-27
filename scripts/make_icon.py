"""Draws images/icon.png, the plugin's gem icon. Needs: pip install cairocffi"""
import pathlib

import cairocffi as cairo

SIZE = 256
DARK, LIGHT = (0.36, 0.22, 0.66), (0.95, 0.90, 1.0)


def shade(amount):
    return tuple(a + (b - a) * amount for a, b in zip(DARK, LIGHT))


def main():
    surface = cairo.ImageSurface(cairo.FORMAT_ARGB32, SIZE, SIZE)
    ctx = cairo.Context(surface)
    radius = 48
    for x, y, start in ((SIZE - radius, radius, -90), (SIZE - radius, SIZE - radius, 0), (radius, SIZE - radius, 90), (radius, radius, 180)):
        ctx.arc(x, y, radius, start * 3.14159265 / 180, (start + 90) * 3.14159265 / 180)
    ctx.close_path()
    background = cairo.LinearGradient(0, 0, 0, SIZE)
    background.add_color_stop_rgb(0, 0.17, 0.14, 0.24)
    background.add_color_stop_rgb(1, 0.09, 0.08, 0.12)
    ctx.set_source(background)
    ctx.fill()

    def at(x, y):
        return SIZE / 2 + x * 190, SIZE / 2 + 4 + y * 190

    top_left, top_right = at(-0.28, -0.38), at(0.28, -0.38)
    left, inner_left, inner_right, right = at(-0.5, -0.1), at(-0.2, -0.1), at(0.2, -0.1), at(0.5, -0.1)
    point = at(0, 0.45)
    facets = [
        ((top_left, inner_left, left), 0.62),
        ((top_left, top_right, inner_right, inner_left), 0.95),
        ((top_right, right, inner_right), 0.45),
        ((left, inner_left, point), 0.35),
        ((inner_left, inner_right, point), 0.66),
        ((inner_right, right, point), 0.12),
    ]
    for points, light in facets:
        ctx.move_to(*points[0])
        for point_ in points[1:]:
            ctx.line_to(*point_)
        ctx.close_path()
        ctx.set_source_rgb(*shade(light))
        ctx.fill_preserve()
        ctx.set_line_width(1.2)
        ctx.stroke()

    out = pathlib.Path(__file__).resolve().parent.parent / "images" / "icon.png"
    surface.write_to_png(str(out))


if __name__ == "__main__":
    main()
