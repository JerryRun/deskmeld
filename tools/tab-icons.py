#!/usr/bin/env python3
"""Generate DeskMeld.TabIconPaths.cs from the SVG files in third-party/tab-icons.

Usage:
  python3 tools/tab-icons.py                      # rewrite DeskMeld.TabIconPaths.cs
  python3 tools/tab-icons.py --preview out.png    # render the icons on tab-like backgrounds

GDI+ cannot draw SVG, so each path is reduced to cubic Beziers inside a 16 x 16
box and emitted as float arrays. The application only needs the generated file.
"""
import math
import os
import re
import sys
import xml.etree.ElementTree as ET

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SOURCE = os.path.join(ROOT, 'third-party', 'tab-icons')
OUTPUT = os.path.join(ROOT, 'DeskMeld.TabIconPaths.cs')
BOX = 16.0

# layer = (svg file, fill override or None, outline colour or None, (x, y, size) or None)
# None keeps the SVG colours. A list replaces the fills shape by shape, in file
# order ('none' drops a shape). A single colour or (top, bottom) gradient pair
# applies to every shape.
POWERSHELL = ('devicon-powershell.svg', ['none', ('#3D9BE9', '#1670C8'), '#FFFFFF', '#FFFFFF'], None, None)
EDGE = ('ri-edge-new-fill.svg', ('#35C1F1', '#0C59A4'), None, None)
CHROME = ('logos-chrome.svg', None, None, None)
# Badges sit in the bottom-right corner over the base icon.
PRIVATE_BADGE = ('ri-lock-2-fill.svg', '#B58CE8', '#12181F', (8, 8, 8))
ADMIN_BADGE = ('ri-shield-check-fill.svg', '#F5B841', '#12181F', (8.6, 8.6, 7.4))
ICONS = [
    ('Edge', [EDGE]),
    ('EdgePrivate', [EDGE, PRIVATE_BADGE]),
    ('Chrome', [CHROME]),
    ('ChromePrivate', [CHROME, PRIVATE_BADGE]),
    ('PowerShell', [POWERSHELL]),
    ('PowerShellAdmin', [POWERSHELL, ADMIN_BADGE]),
    ('Wsl', [('logos-linux-tux.svg', None, None, None)]),
    ('Floe', [('ri-terminal-box-fill.svg', '#35BFA9', None, None)]),
    ('Bell', [('mdi-bell-outline.svg', '#FFFFFF', None, None)]),
    ('AgentApproval', [('ri-shield-check-fill.svg', '#E8EEF4', None, None)]),
]

TOKEN = re.compile(r'[MmLlHhVvCcSsQqTtAaZz]|[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?')
IDENTITY = (1.0, 0.0, 0.0, 1.0, 0.0, 0.0)


def multiply(m, n):
    return (m[0] * n[0] + m[2] * n[1], m[1] * n[0] + m[3] * n[1],
            m[0] * n[2] + m[2] * n[3], m[1] * n[2] + m[3] * n[3],
            m[0] * n[4] + m[2] * n[5] + m[4], m[1] * n[4] + m[3] * n[5] + m[5])


def parse_transform(text):
    result = IDENTITY
    for name, arguments in re.findall(r'(\w+)\s*\(([^)]*)\)', text or ''):
        values = [float(value) for value in re.split(r'[ ,]+', arguments.strip()) if value]
        if name == 'translate':
            matrix = (1, 0, 0, 1, values[0], values[1] if len(values) > 1 else 0)
        elif name == 'scale':
            matrix = (values[0], 0, 0, values[1] if len(values) > 1 else values[0], 0, 0)
        elif name == 'matrix' and len(values) == 6:
            matrix = tuple(values)
        elif name == 'rotate':
            angle = math.radians(values[0])
            cosine, sine = math.cos(angle), math.sin(angle)
            cx, cy = values[1] if len(values) > 1 else 0, values[2] if len(values) > 2 else 0
            matrix = multiply(multiply((1, 0, 0, 1, cx, cy), (cosine, sine, -sine, cosine, 0, 0)), (1, 0, 0, 1, -cx, -cy))
        else:
            raise ValueError('unsupported transform ' + name)
        result = multiply(result, matrix)
    return result


def arc_segments(start, rx, ry, rotation, large, sweep, end):
    """Endpoint-to-centre conversion, returning cubic segments."""
    x0, y0 = start
    x1, y1 = end
    rx, ry = abs(rx), abs(ry)
    if rx == 0 or ry == 0 or (x0 == x1 and y0 == y1):
        return [(start, end, end)]
    phi = math.radians(rotation)
    cosine, sine = math.cos(phi), math.sin(phi)
    dx, dy = (x0 - x1) / 2, (y0 - y1) / 2
    px, py = cosine * dx + sine * dy, -sine * dx + cosine * dy
    ratio = px * px / (rx * rx) + py * py / (ry * ry)
    if ratio > 1:
        factor = math.sqrt(ratio)
        rx, ry = rx * factor, ry * factor
    sign = -1 if large == sweep else 1
    divisor = rx * rx * py * py + ry * ry * px * px
    coefficient = 0 if divisor == 0 else sign * math.sqrt(max(0, (rx * rx * ry * ry - divisor) / divisor))
    cxp, cyp = coefficient * rx * py / ry, coefficient * -ry * px / rx
    cx, cy = cosine * cxp - sine * cyp + (x0 + x1) / 2, sine * cxp + cosine * cyp + (y0 + y1) / 2

    def angle(ux, uy, vx, vy):
        value = math.atan2(ux * vy - uy * vx, ux * vx + uy * vy)
        return 2 * math.pi + value if value < 0 else value

    ux, uy = (px - cxp) / rx, (py - cyp) / ry
    vx, vy = (-px - cxp) / rx, (-py - cyp) / ry
    theta = angle(1, 0, ux, uy)
    delta = angle(ux, uy, vx, vy)
    if not sweep and delta > 0:
        delta -= 2 * math.pi
    elif sweep and delta < 0:
        delta += 2 * math.pi
    count = max(1, math.ceil(abs(delta) / (math.pi / 2)))
    step = delta / count
    kappa = 4 / 3 * math.tan(step / 4)

    def point(a):
        return (cx + rx * math.cos(a) * cosine - ry * math.sin(a) * sine,
                cy + rx * math.cos(a) * sine + ry * math.sin(a) * cosine)

    def slope(a):
        return (-rx * math.sin(a) * cosine - ry * math.cos(a) * sine,
                -rx * math.sin(a) * sine + ry * math.cos(a) * cosine)

    segments = []
    for index in range(count):
        first, second = theta + index * step, theta + (index + 1) * step
        p1, s1, p2, s2 = point(first), slope(first), point(second), slope(second)
        segments.append(((p1[0] + kappa * s1[0], p1[1] + kappa * s1[1]),
                         (p2[0] - kappa * s2[0], p2[1] - kappa * s2[1]), p2))
    return segments


def parse_path(data):
    """Return subpaths: [{start, segments[(c1, c2, end)]}] with cubics only."""
    tokens = TOKEN.findall(data)
    subpaths, current = [], None
    position = start = (0.0, 0.0)
    command, index, control, previous = None, 0, None, None
    while index < len(tokens):
        if tokens[index].isalpha():
            command, index = tokens[index], index + 1
            if command in 'Zz':
                if current:
                    if position != current['start']:
                        current['segments'].append((position, current['start'], current['start']))
                    subpaths.append(current)
                position = start
                current, command, control = None, None, None
                continue
        if command is None:
            raise ValueError('path data continues without a command')
        upper, relative = command.upper(), command.islower()

        def number():
            nonlocal index
            value, index = float(tokens[index]), index + 1
            return value

        def point(x, y):
            return (position[0] + x, position[1] + y) if relative else (x, y)

        def quadratic(corner, end):
            return ((position[0] + 2 / 3 * (corner[0] - position[0]), position[1] + 2 / 3 * (corner[1] - position[1])),
                    (end[0] + 2 / 3 * (corner[0] - end[0]), end[1] + 2 / 3 * (corner[1] - end[1])), end)

        def add(segments, last_control, last_command):
            nonlocal current, position, control, previous
            if current is None:
                current = {'start': position, 'segments': []}
            current['segments'].extend(segments)
            position, control, previous = segments[-1][2], last_control, last_command

        if upper == 'M':
            if current:
                subpaths.append(current)
            position = start = point(number(), number())
            current, control, previous = None, None, None
            command = 'l' if relative else 'L'
        elif upper == 'L':
            end = point(number(), number())
            add([(position, end, end)], None, 'L')
        elif upper == 'H':
            x = number()
            end = (position[0] + x if relative else x, position[1])
            add([(position, end, end)], None, 'L')
        elif upper == 'V':
            y = number()
            end = (position[0], position[1] + y if relative else y)
            add([(position, end, end)], None, 'L')
        elif upper == 'C':
            first, second, end = point(number(), number()), point(number(), number()), point(number(), number())
            add([(first, second, end)], second, 'C')
        elif upper == 'S':
            first = (2 * position[0] - control[0], 2 * position[1] - control[1]) if previous == 'C' and control else position
            second, end = point(number(), number()), point(number(), number())
            add([(first, second, end)], second, 'C')
        elif upper in 'QT':
            if previous == 'Q' and control:
                corner = (2 * position[0] - control[0], 2 * position[1] - control[1])
            elif upper == 'Q':
                corner = point(number(), number())
            else:
                corner = position
            add([quadratic(corner, point(number(), number()))], corner, 'Q')
        elif upper == 'A':
            rx, ry, rotation = number(), number(), number()
            large, sweep = int(number()), int(number())
            add(arc_segments(position, rx, ry, rotation, large, sweep, point(number(), number())), None, 'A')
    if current:
        subpaths.append(current)
    return subpaths


def shape_path(element):
    """Describe a basic SVG shape with path data."""
    tag = element.tag.rsplit('}', 1)[-1]
    if tag not in ('circle', 'ellipse', 'rect'):
        return None

    def value(name, default=0):
        return float(element.get(name, default))

    if tag == 'rect':
        x, y, width, height = value('x'), value('y'), value('width'), value('height')
        return 'M%s %s h%s v%s h%sz' % (x, y, width, height, -width)
    cx, cy = value('cx'), value('cy')
    rx, ry = (value('r'), value('r')) if tag == 'circle' else (value('rx'), value('ry'))
    return 'M%s %s a%s %s 0 1 0 %s 0 a%s %s 0 1 0 %s 0z' % (cx - rx, cy, rx, ry, 2 * rx, rx, ry, -2 * rx)


def rgba(colour, opacity=1.0):
    if len(colour) == 4:
        colour = '#' + ''.join(character * 2 for character in colour[1:])
    return tuple(int(colour[index:index + 2], 16) for index in (1, 3, 5)) + (int(round(255 * opacity)),)


def bounds(subpaths):
    """Return (min x, min y, max x, max y) of the sampled curves."""
    lowest_x = lowest_y = math.inf
    highest_x = highest_y = -math.inf
    for points in subpaths:
        start = points[0:2]
        for index in range(2, len(points), 6):
            first, second, end = points[index:index + 2], points[index + 2:index + 4], points[index + 4:index + 6]
            for step in range(9):
                t = step / 8
                u = 1 - t
                x = u ** 3 * start[0] + 3 * u * u * t * first[0] + 3 * u * t * t * second[0] + t ** 3 * end[0]
                y = u ** 3 * start[1] + 3 * u * u * t * first[1] + 3 * u * t * t * second[1] + t ** 3 * end[1]
                lowest_x, lowest_y = min(lowest_x, x), min(lowest_y, y)
                highest_x, highest_y = max(highest_x, x), max(highest_y, y)
            start = end
    return lowest_x, lowest_y, highest_x, highest_y


def read_svg(name, override=None):
    """Return (shapes, bounds); each shape is (subpaths, paint, even_odd) in user units.

    Paint is ('solid', rgba) or ('gradient', start, end, rgba, rgba).
    """
    shapes, box = [], [math.inf, math.inf, -math.inf, -math.inf]
    root = ET.parse(os.path.join(SOURCE, name)).getroot()
    view = [float(value) for value in root.get('viewBox', '0 0 1 1').split()]
    width, height = view[2], view[3]  # 1em and similar are discarded
    if not re.search(r'[a-z]', root.get('width', '') + root.get('height', '')):
        width, height = float(root.get('width') or view[2]), float(root.get('height') or view[3])

    def number_or_percent(text, default, extent):
        if text is None:
            return default * extent
        return float(text[:-1]) / 100 * extent if text.endswith('%') else float(text)

    def solid(fill, opacity):
        if not re.fullmatch(r'#([0-9a-fA-F]{3}|[0-9a-fA-F]{6})', fill):
            if override:  # every fill will be replaced by the caller's override
                return ('solid', rgba('#000000'))
            raise ValueError('%s has an unsupported fill %s' % (name, fill))
        return ('solid', rgba(fill, opacity))

    def paint(fill, opacity, subpaths):
        if not fill.startswith('url('):
            return solid(fill, opacity)
        identifier = fill[fill.index('#') + 1:fill.rindex(')')]
        gradient = [element for element in root.iter() if element.get('id') == identifier]
        if not gradient:
            raise ValueError('%s references a missing gradient' % name)
        gradient = gradient[0]
        if gradient.tag.rsplit('}', 1)[-1] != 'linearGradient':
            raise ValueError('%s uses a non-linear gradient' % name)
        stops = sorted((float(stop.get('offset', '0').rstrip('%')) / (100 if stop.get('offset', '').endswith('%') else 1), stop)
                       for stop in gradient if stop.tag.rsplit('}', 1)[-1] == 'stop')
        if not stops:
            raise ValueError('%s has a gradient without stops' % name)
        # Only the first and last stop matter at tab icon sizes.
        colours = [rgba(stop.get('stop-color', '#000000'), float(stop.get('stop-opacity', 1))) for _, stop in (stops[0], stops[-1])]
        if gradient.get('gradientUnits') == 'userSpaceOnUse':
            base, extent = (0, 0), (width, height)
        else:  # objectBoundingBox: percentages are relative to the painted path
            left, top, right, bottom = bounds(subpaths)
            base, extent = (left, top), (right - left, bottom - top)
        names = ('x1', 'y1', 'x2', 'y2')
        vector = [number_or_percent(gradient.get(names[index]), (0, 0, 1, 0)[index], extent[index % 2]) + base[index % 2]
                  for index in range(4)]
        return ('gradient', (vector[0], vector[1]), (vector[2], vector[3]), colours[0], colours[1])

    def walk(element, matrix, fill, rule, opacity):
        tag = element.tag.rsplit('}', 1)[-1]
        if tag in ('defs', 'title', 'desc', 'metadata', 'style'):
            return
        if 'transform' in element.attrib:
            matrix = multiply(matrix, parse_transform(element.get('transform')))
        fill, rule = element.get('fill', fill), element.get('fill-rule', rule)
        opacity = opacity * float(element.get('fill-opacity', 1))
        data = element.get('d') if tag == 'path' else shape_path(element)
        if data:
            # Strokes and filtered shadows have no outline in the tab icons; skip them.
            if fill == 'none' or element.get('stroke') or element.get('filter'):
                return
            subpaths = []
            for subpath in parse_path(data):
                points = [matrix[0] * subpath['start'][0] + matrix[2] * subpath['start'][1] + matrix[4],
                          matrix[1] * subpath['start'][0] + matrix[3] * subpath['start'][1] + matrix[5]]
                for segment in subpath['segments']:
                    points.extend(value for corner in segment for value in (
                        matrix[0] * corner[0] + matrix[2] * corner[1] + matrix[4],
                        matrix[1] * corner[0] + matrix[3] * corner[1] + matrix[5]))
                subpaths.append(points)
            left, top, right, bottom = bounds(subpaths)
            box[:] = [min(box[0], left), min(box[1], top), max(box[2], right), max(box[3], bottom)]
            shapes.append((subpaths, paint(fill, opacity, subpaths), rule == 'evenodd'))
        for child in element:
            walk(child, matrix, fill, rule, opacity)

    matrix = (width / view[2], 0, 0, height / view[3], 0, 0)
    if 'transform' in root.attrib:
        matrix = multiply(matrix, parse_transform(root.get('transform')))
    walk(root, multiply(matrix, (1, 0, 0, 1, -view[0], -view[1])), '#000000', 'nonzero', 1.0)
    return shapes, box


def build():
    """Return {icon name: [(subpaths, paint, even_odd, outline)]} in the 16 x 16 box."""
    icons = {}
    for name, layers in ICONS:
        shapes = []
        for file, override, outline, placement in layers:
            source, box = read_svg(file, override)
            size, (offset_x, offset_y) = (placement[2], placement[:2]) if placement else (BOX, (0, 0))
            width, height = box[2] - box[0], box[3] - box[1]
            factor = size / max(width, height)
            dx = offset_x + (size - width * factor) / 2 - box[0] * factor
            dy = offset_y + (size - height * factor) / 2 - box[1] * factor
            for index, (subpaths, original, even_odd) in enumerate(source):
                chosen = override[index] if isinstance(override, list) else override
                if chosen == 'none':
                    continue
                if chosen is None:
                    current = original
                elif isinstance(chosen, tuple):  # top-to-bottom gradient over the placed layer
                    current = ('gradient', (dx, dy), (dx, dy + size), rgba(chosen[0]), rgba(chosen[1]))
                else:
                    current = ('solid', rgba(chosen))
                moved = [[value * factor + (dx if position % 2 == 0 else dy) for position, value in enumerate(points)]
                         for points in subpaths]
                if current[0] == 'gradient':
                    transformed = [value * factor + (dx if position % 2 == 0 else dy)
                                   for point in current[1:3] for position, value in enumerate(point)]
                    current = ('gradient', tuple(transformed[:2]), tuple(transformed[2:]), current[3], current[4])
                if outline:
                    # The winding fill closes the check mark hole; it shows as the outline colour.
                    shapes.append((moved, ('solid', rgba(outline)), False, None))
                shapes.append((moved, current, even_odd, outline))
        icons[name] = shapes
    return icons


def emit(icons):
    def literal(value):
        whole, _, fraction = ('%.3f' % value).partition('.')
        fraction = fraction.rstrip('0')
        return whole + '.' + fraction + 'f' if fraction else whole

    def point(x, y):
        return 'new PointF(%s, %s)' % (literal(x), literal(y))

    def colour(value):
        red, green, blue, alpha = value
        if alpha == 255:
            return 'Color.FromArgb(%d, %d, %d)' % (red, green, blue)
        return 'Color.FromArgb(%d, %d, %d, %d)' % (alpha, red, green, blue)

    lines = ['// <auto-generated>', '// Generated by tools/tab-icons.py from third-party/tab-icons. Do not edit.',
             '// </auto-generated>', 'using System;', 'using System.Drawing;', '', 'internal sealed class TabIconShape', '{',
             '    internal readonly float[][] Subpaths;', '    internal readonly bool EvenOdd;',
             '    internal readonly Color Fill, Fill2, Outline;', '    internal readonly PointF GradientFrom, GradientTo;', '',
             '    internal TabIconShape(float[][] subpaths, bool evenOdd, Color fill, Color fill2, PointF from, PointF to, Color outline)',
             '    { Subpaths = subpaths; EvenOdd = evenOdd; Fill = fill; Fill2 = fill2; GradientFrom = from; GradientTo = to; Outline = outline; }', '}', '',
             'internal static class WorkspaceTabIconPaths', '{',
             '    // x0 y0 followed by cubic Bezier segments c1x c1y c2x c2y x y, in a 16 x 16 box.']
    for name, shapes in icons.items():
        lines.append('    internal static readonly TabIconShape[] %s = {' % name)
        for subpaths, paint, even_odd, outline in shapes:
            lines.append('        new TabIconShape(new float[][] {')
            for points in subpaths:
                lines.append('            new float[] { %s },' % ', '.join(literal(value) for value in points))
            lines[-1] = lines[-1][:-1]
            if paint[0] == 'solid':
                arguments = '%s, Color.Empty, PointF.Empty, PointF.Empty' % colour(paint[1])
            else:
                arguments = '%s, %s, %s, %s' % (colour(paint[3]), colour(paint[4]), point(*paint[1]), point(*paint[2]))
            lines.append('        }, %s, %s, %s),' % ('true' if even_odd else 'false', arguments,
                         colour(rgba(outline)) if outline else 'Color.Empty'))
        lines.append('    };')
    lines.append('}')
    with open(OUTPUT, 'w', encoding='utf-8', newline='\n') as handle:
        handle.write('\n'.join(lines) + '\n')


def preview(icons, path):
    """Scanline-render each icon at two sizes (needs Pillow)."""
    from PIL import Image

    def rasterize(shapes, size, supersample=8):
        side = size * supersample
        image = Image.new('RGB', (side, side), (32, 32, 32))
        for subpaths, paint, even_odd, _ in shapes:
            edges = []
            for points in subpaths:
                start = (points[0] * side / BOX, points[1] * side / BOX)
                for index in range(2, len(points), 6):
                    c1 = (points[index] * side / BOX, points[index + 1] * side / BOX)
                    c2 = (points[index + 2] * side / BOX, points[index + 3] * side / BOX)
                    end = (points[index + 4] * side / BOX, points[index + 5] * side / BOX)
                    before = start
                    for step in range(1, 9):
                        t = step / 8
                        u = 1 - t
                        at = (u ** 3 * start[0] + 3 * u * u * t * c1[0] + 3 * u * t * t * c2[0] + t ** 3 * end[0],
                              u ** 3 * start[1] + 3 * u * u * t * c1[1] + 3 * u * t * t * c2[1] + t ** 3 * end[1])
                        edges.append((before, at))
                        before = at
                    start = end
            pixels = image.load()
            lowest = min(min(edge[0][1], edge[1][1]) for edge in edges)
            highest = max(max(edge[0][1], edge[1][1]) for edge in edges)
            if paint[0] == 'solid':
                from_colour = to_colour = paint[1]
                origin, vector = (0.0, 0.0), (0.0, 0.0)
            else:
                from_colour, to_colour = paint[3], paint[4]
                origin = (paint[1][0] * side / BOX, paint[1][1] * side / BOX)
                vector = (paint[2][0] * side / BOX - origin[0], paint[2][1] * side / BOX - origin[1])
            length = vector[0] ** 2 + vector[1] ** 2

            def draw_span(first, last):
                for column in range(max(0, int(first)), min(side, int(last) + 1)):
                    t = 0 if length == 0 else min(1, max(0, ((column + 0.5 - origin[0]) * vector[0] + (row + 0.5 - origin[1]) * vector[1]) / length))
                    mixed = tuple(int(round(from_colour[channel] * (1 - t) + to_colour[channel] * t)) for channel in range(4))
                    alpha = mixed[3] / 255
                    base = pixels[column, row]
                    pixels[column, row] = tuple(int(round(mixed[channel] * alpha + base[channel] * (1 - alpha))) for channel in range(3))

            for row in range(max(0, int(lowest)), min(side, int(highest) + 1)):
                y = row + 0.5
                crossings = sorted((a[0] + (b[0] - a[0]) * (y - a[1]) / (b[1] - a[1]), 1 if b[1] > a[1] else -1)
                                   for a, b in edges if (a[1] <= y < b[1]) or (b[1] <= y < a[1]))
                winding, opened = 0, None
                for index, (x, direction) in enumerate(crossings):
                    if even_odd:
                        if index % 2 == 0:
                            opened = x
                        elif opened is not None:
                            draw_span(opened, x)
                            opened = None
                    else:
                        if winding == 0:
                            opened = x
                        winding += direction
                        if winding == 0 and opened is not None:
                            draw_span(opened, x)
                            opened = None
        return image.resize((size, size), Image.LANCZOS)

    sheet = Image.new('RGB', (60 + 96 * len(icons), 40 + 64 * 2), (32, 32, 32))
    for column, (name, shapes) in enumerate(icons.items()):
        for index, size in enumerate((16, 32)):
            sheet.paste(rasterize(shapes, size), (30 + column * 96 + 16 - size // 2, 20 + index * 64))
    sheet.save(path)


def main():
    if len(sys.argv) > 2 and sys.argv[1] == '--preview':
        preview(build(), sys.argv[2])
        return
    emit(build())
    print('wrote', OUTPUT)


if __name__ == '__main__':
    main()
