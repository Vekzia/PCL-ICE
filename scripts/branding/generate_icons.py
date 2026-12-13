#!/usr/bin/env python3
"""Build PCL Ice Edition artwork without installing Python packages.

Run from any directory:
    python3 scripts/branding/generate_icons.py
    python3 scripts/branding/generate_icons.py --check

The editable masters are icon.svg and ice-mark.svg. This script derives a
font-independent wordmark, a 512 px icon.png, a 1024 px macOS icon-mac.png,
a multi-resolution Windows ICO and a modern PNG-backed ICNS. All raster
assets are encoded with Python's standard library. Rendering uses an existing
librsvg + Cairo installation through ctypes (no subprocess or network access).
"""
from __future__ import annotations

import argparse
import ctypes as C
import ctypes.util
import hashlib
from pathlib import Path
import struct
import sys
import xml.etree.ElementTree as ET
import zlib

ROOT = Path(__file__).resolve().parents[2]
ASSETS = ROOT / "PCL.Launcher" / "Assets" / "Images"
SVG_NS = "http://www.w3.org/2000/svg"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"
ICO_SIZES = (16, 20, 24, 32, 40, 48, 64, 96, 128, 256)
ICNS_SIZES = (
    (b"icp4", 16), (b"icp5", 32), (b"icp6", 64), (b"ic07", 128),
    (b"ic08", 256), (b"ic09", 512), (b"ic10", 1024),
    (b"ic11", 32), (b"ic12", 64), (b"ic13", 256), (b"ic14", 512),
)
ET.register_namespace("", SVG_NS)


class GError(C.Structure):
    _fields_ = [("domain", C.c_uint32), ("code", C.c_int), ("message", C.c_char_p)]


class RsvgRectangle(C.Structure):
    _fields_ = [("x", C.c_double), ("y", C.c_double),
                ("width", C.c_double), ("height", C.c_double)]


class SvgRenderer:
    """Small, read-only native SVG renderer; surfaces are released per render."""

    def __init__(self) -> None:
        def load(name: str) -> C.CDLL:
            path = ctypes.util.find_library(name)
            if not path:
                raise RuntimeError(f"Native library {name!r} is required; install it outside this generator.")
            return C.CDLL(path)

        self.rsvg = load("rsvg-2")
        self.cairo = load("cairo")
        self.gobject = load("gobject-2.0")
        self.glib = load("glib-2.0")
        self.rsvg.rsvg_handle_new_from_data.argtypes = [C.c_void_p, C.c_size_t, C.POINTER(C.POINTER(GError))]
        self.rsvg.rsvg_handle_new_from_data.restype = C.c_void_p
        self.rsvg.rsvg_handle_render_document.argtypes = [C.c_void_p, C.c_void_p, C.POINTER(RsvgRectangle), C.POINTER(C.POINTER(GError))]
        self.rsvg.rsvg_handle_render_document.restype = C.c_int
        for name, args, result in (
            ("cairo_image_surface_create", [C.c_int, C.c_int, C.c_int], C.c_void_p),
            ("cairo_create", [C.c_void_p], C.c_void_p),
            ("cairo_surface_status", [C.c_void_p], C.c_int),
            ("cairo_status", [C.c_void_p], C.c_int),
            ("cairo_surface_flush", [C.c_void_p], None),
            ("cairo_image_surface_get_stride", [C.c_void_p], C.c_int),
            ("cairo_image_surface_get_data", [C.c_void_p], C.c_void_p),
            ("cairo_destroy", [C.c_void_p], None),
            ("cairo_surface_destroy", [C.c_void_p], None),
        ):
            fn = getattr(self.cairo, name)
            fn.argtypes, fn.restype = args, result
        self.gobject.g_object_unref.argtypes = [C.c_void_p]
        self.glib.g_error_free.argtypes = [C.POINTER(GError)]

    def _error(self, error: C.POINTER(GError)) -> str:
        if not error:
            return "Unknown rendering error"
        message = error.contents.message.decode("utf-8", errors="replace")
        self.glib.g_error_free(error)
        return message

    def render(self, svg: bytes, size: int) -> bytes:
        # Area filtering premultiplied samples avoids dark fringes on transparency.
        samples = 4 if size <= 256 else 2 if size == 512 else 1
        dimension = size * samples
        error = C.POINTER(GError)()
        buffer = C.create_string_buffer(svg)
        handle = self.rsvg.rsvg_handle_new_from_data(buffer, len(svg), C.byref(error))
        if not handle:
            raise RuntimeError(self._error(error))
        surface = self.cairo.cairo_image_surface_create(0, dimension, dimension)  # CAIRO_FORMAT_ARGB32
        context = self.cairo.cairo_create(surface)
        try:
            if self.cairo.cairo_surface_status(surface) or self.cairo.cairo_status(context):
                raise RuntimeError("Cairo surface allocation failed")
            viewport = RsvgRectangle(0, 0, dimension, dimension)
            if not self.rsvg.rsvg_handle_render_document(handle, context, C.byref(viewport), C.byref(error)):
                raise RuntimeError(self._error(error))
            self.cairo.cairo_surface_flush(surface)
            stride = self.cairo.cairo_image_surface_get_stride(surface)
            data = C.string_at(self.cairo.cairo_image_surface_get_data(surface), stride * dimension)
            channel_order = (2, 1, 0, 3) if sys.byteorder == "little" else (1, 2, 3, 0)
            red, green, blue, alpha = channel_order
            offsets = [y * stride + x * 4 for y in range(samples) for x in range(samples)]
            count = samples * samples
            result = bytearray(size * size * 4)
            for y in range(size):
                row = y * samples * stride
                for x in range(size):
                    source = row + x * samples * 4
                    sums = [0, 0, 0, 0]
                    for delta in offsets:
                        p = source + delta
                        sums[0] += data[p + red]
                        sums[1] += data[p + green]
                        sums[2] += data[p + blue]
                        sums[3] += data[p + alpha]
                    target = (y * size + x) * 4
                    a = sums[3]
                    if a:
                        for channel in range(3):
                            result[target + channel] = min(255, (sums[channel] * 255 + a // 2) // a)
                        result[target + 3] = (a + count // 2) // count
            return bytes(result)
        finally:
            self.cairo.cairo_destroy(context)
            self.cairo.cairo_surface_destroy(surface)
            self.gobject.g_object_unref(handle)


def png_chunk(kind: bytes, payload: bytes) -> bytes:
    return struct.pack(">I", len(payload)) + kind + payload + struct.pack(">I", zlib.crc32(kind + payload) & 0xFFFFFFFF)


def encode_png(size: int, rgba: bytes) -> bytes:
    if len(rgba) != size * size * 4:
        raise ValueError("RGBA length does not match dimensions")
    rows = bytearray()
    stride = size * 4
    for y in range(size):
        row = rgba[y * stride:(y + 1) * stride]
        rows.append(1)  # PNG Sub filter, deterministic and effective for gradients.
        rows.extend((value - (row[x - 4] if x >= 4 else 0)) & 255 for x, value in enumerate(row))
    return b"".join((
        PNG_SIGNATURE,
        png_chunk(b"IHDR", struct.pack(">IIBBBBB", size, size, 8, 6, 0, 0, 0)),
        png_chunk(b"sRGB", b"\x00"),
        png_chunk(b"tEXt", b"Software\x00PCL Ice Edition brand asset generator"),
        png_chunk(b"IDAT", zlib.compress(bytes(rows), 9)),
        png_chunk(b"IEND", b""),
    ))


def decode_png(data: bytes) -> tuple[int, bytes]:
    """Validate CRCs and decode this generator's lossless RGBA PNG format."""
    if not data.startswith(PNG_SIGNATURE):
        raise ValueError("Invalid PNG signature")
    pos, size, compressed, ended = 8, 0, bytearray(), False
    while pos < len(data):
        length = struct.unpack_from(">I", data, pos)[0]
        kind, payload = data[pos + 4:pos + 8], data[pos + 8:pos + 8 + length]
        stored_crc = struct.unpack_from(">I", data, pos + 8 + length)[0]
        if zlib.crc32(kind + payload) & 0xFFFFFFFF != stored_crc:
            raise ValueError(f"Invalid PNG CRC for {kind!r}")
        if kind == b"IHDR":
            width, height, depth, color, compression, filtering, interlace = struct.unpack(">IIBBBBB", payload)
            if width != height or (depth, color, compression, filtering, interlace) != (8, 6, 0, 0, 0):
                raise ValueError("Expected square, non-interlaced RGBA8 PNG")
            size = width
        elif kind == b"IDAT":
            compressed.extend(payload)
        elif kind == b"IEND":
            ended = True
        pos += length + 12
    if not ended or not size or pos != len(data):
        raise ValueError("Incomplete PNG")
    stride = size * 4
    raw = zlib.decompress(compressed)
    if len(raw) != size * (stride + 1):
        raise ValueError("Invalid decompressed PNG size")
    rgba = bytearray(size * stride)
    for y in range(size):
        row = raw[y * (stride + 1):(y + 1) * (stride + 1)]
        if row[0] != 1:
            raise ValueError("Expected PNG Sub filter")
        destination = y * stride
        for x, value in enumerate(row[1:]):
            rgba[destination + x] = (value + (rgba[destination + x - 4] if x >= 4 else 0)) & 255
    return size, bytes(rgba)


def make_dib(size: int, rgba: bytes) -> bytes:
    pixels, mask = bytearray(), bytearray()
    mask_stride = ((size + 31) // 32) * 4
    for y in range(size - 1, -1, -1):
        mask_row = bytearray(mask_stride)
        for x in range(size):
            p = (y * size + x) * 4
            r, g, b, a = rgba[p:p + 4]
            pixels.extend((b, g, r, a))
            if not a:
                mask_row[x // 8] |= 0x80 >> (x % 8)
        mask.extend(mask_row)
    header = struct.pack("<IiiHHIIiiII", 40, size, size * 2, 1, 32, 0,
                         len(pixels) + len(mask), 0, 0, 0, 0)
    return header + pixels + mask


def make_ico(images: dict[int, bytes]) -> bytes:
    entries, bodies = bytearray(), bytearray()
    offset = 6 + len(ICO_SIZES) * 16
    for size in ICO_SIZES:
        body = encode_png(size, images[size]) if size == 256 else make_dib(size, images[size])
        entries.extend(struct.pack("<BBBBHHII", size % 256, size % 256, 0, 0, 1, 32, len(body), offset))
        bodies.extend(body)
        offset += len(body)
    return struct.pack("<HHH", 0, 1, len(ICO_SIZES)) + entries + bodies


def make_icns(images: dict[int, bytes]) -> bytes:
    chunks, table = bytearray(), bytearray()
    for kind, size in ICNS_SIZES:
        payload = encode_png(size, images[size])
        header = struct.pack(">4sI", kind, len(payload) + 8)
        table.extend(header)
        chunks.extend(header + payload)
    toc = struct.pack(">4sI", b"TOC ", len(table) + 8) + table
    return b"icns" + struct.pack(">I", 8 + len(toc) + len(chunks)) + toc + chunks


def mac_svg(master: bytes) -> bytes:
    root = ET.fromstring(master)
    defs = root.find(f"{{{SVG_NS}}}defs")
    if defs is None:
        raise ValueError("The master must contain definitions")
    shadow_filter = ET.SubElement(defs, f"{{{SVG_NS}}}filter", {
        "id": "mac-shadow", "x": "-20%", "y": "-20%", "width": "140%", "height": "150%",
        "color-interpolation-filters": "sRGB",
    })
    ET.SubElement(shadow_filter, f"{{{SVG_NS}}}feGaussianBlur", {"stdDeviation": "12"})
    visual = [child for child in root if child.tag.split("}")[-1] not in ("defs", "title", "desc")]
    for child in visual:
        root.remove(child)
    ET.SubElement(root, f"{{{SVG_NS}}}rect", {
        "x": "100", "y": "114", "width": "824", "height": "824", "rx": "183",
        "fill": "#04152E", "fill-opacity": ".2", "filter": "url(#mac-shadow)",
    })
    group = ET.SubElement(root, f"{{{SVG_NS}}}g", {"transform": "translate(64 64) scale(.875)"})
    group.extend(visual)
    return ET.tostring(root, encoding="utf-8")


# Geometric, original outlined lettering; no installed or bundled font required.
GLYPHS = {
    "P": (78, "M0 0H48Q78 0 78 30Q78 60 48 60H22V100H0Z M22 19V41H46Q56 41 56 30Q56 19 46 19Z"),
    "C": (84, "M83 13 69 29Q59 18 43 18Q22 18 22 50Q22 82 43 82Q59 82 69 71L83 87Q67 102 43 102Q0 102 0 50Q0-2 43-2Q67-2 83 13Z"),
    "L": (73, "M0 0H22V80H73V100H0Z"),
    "I": (24, "M0 0H24V100H0Z"),
    "E": (75, "M0 0H75V19H22V40H68V59H22V81H75V100H0Z"),
    "D": (87, "M0 0H39Q87 0 87 50Q87 100 39 100H0Z M22 20V80H37Q64 80 64 50Q64 20 37 20Z"),
    "T": (84, "M0 0H84V20H53V100H31V20H0Z"),
    "O": (90, "M45-2Q90-2 90 50Q90 102 45 102Q0 102 0 50Q0-2 45-2Z M45 20Q22 20 22 50Q22 80 45 80Q68 80 68 50Q68 20 45 20Z"),
    "N": (88, "M0 0H23L66 63V0H88V100H65L22 36V100H0Z"),
}


def make_wordmark(mark: bytes) -> bytes:
    root = ET.Element(f"{{{SVG_NS}}}svg", {
        "width": "1160", "height": "320", "viewBox": "0 0 1160 320", "role": "img",
        "aria-labelledby": "ice-wordmark-title ice-wordmark-description",
    })
    ET.SubElement(root, f"{{{SVG_NS}}}title", {"id": "ice-wordmark-title"}).text = "PCL Ice Edition"
    ET.SubElement(root, f"{{{SVG_NS}}}desc", {"id": "ice-wordmark-description"}).text = "Faceted iceberg play mark beside geometric PCL ICE EDITION lettering."
    master = ET.fromstring(mark)
    for child in master:
        if child.tag.split("}")[-1] == "defs":
            root.append(child)
    group = ET.SubElement(root, f"{{{SVG_NS}}}g", {"transform": "scale(.305)"})
    for child in master:
        if child.tag.split("}")[-1] not in ("defs", "title", "desc"):
            group.append(child)

    def letters(text: str, x: float, y: float, scale: float, color: str, spacing: int) -> None:
        group = ET.SubElement(root, f"{{{SVG_NS}}}g", {
            "transform": f"translate({x:g} {y:g}) scale({scale:g})", "fill": color, "fill-rule": "evenodd",
        })
        cursor = 0
        for letter in text:
            width, path = GLYPHS[letter]
            ET.SubElement(group, f"{{{SVG_NS}}}path", {"d": path, "transform": f"translate({cursor} 0)"})
            cursor += width + spacing

    letters("PCL", 330, 54, .5, "#4281AD", 18)
    letters("ICE", 330, 128, 1.35, "#1376D2", 16)
    letters("EDITION", 661, 191, .72, "#39739D", 12)
    ET.indent(root, space="  ")
    return ET.tostring(root, encoding="utf-8", xml_declaration=True) + b"\n"


def validate_raster(size: int, pixels: bytes, label: str) -> None:
    corners = (0, size - 1, (size - 1) * size, size * size - 1)
    if any(pixels[p * 4 + 3] for p in corners):
        raise ValueError(f"{label}: opaque corner")
    alphas = pixels[3::4]
    if not any(0 < a < 255 for a in alphas) or max(alphas) != 255:
        raise ValueError(f"{label}: alpha channel lost antialiasing or opaque artwork")


def validate_assets() -> None:
    for name in ("icon.svg", "ice-mark.svg", "ice-wordmark.svg"):
        root = ET.fromstring((ASSETS / name).read_bytes())
        tags = [child.tag.split("}")[-1] for child in root.iter()]
        if "image" in tags or "text" in tags:
            raise ValueError(f"{name}: artwork must be vector paths, without embedded bitmap or text")
        ids = [child.get("id") for child in root.iter() if child.get("id")]
        if len(ids) != len(set(ids)):
            raise ValueError(f"{name}: duplicate SVG identifiers")
        print(f"{name}: pure vector; viewBox={root.get('viewBox')}; {tags.count('path')} paths")
    for name, expected in (("icon.png", 512), ("icon-mac.png", 1024)):
        size, pixels = decode_png((ASSETS / name).read_bytes())
        if size != expected:
            raise ValueError(f"{name}: wrong dimensions")
        validate_raster(size, pixels, name)
        print(f"{name}: {size}x{size} RGBA8; CRCs valid; transparent corners; antialiased edges")

    data = (ASSETS / "icon.ico").read_bytes()
    if struct.unpack_from("<HHH", data) != (0, 1, len(ICO_SIZES)):
        raise ValueError("Invalid ICO header")
    expected_offset = 6 + 16 * len(ICO_SIZES)
    for index, expected_size in enumerate(ICO_SIZES):
        w, h, colors, reserved, planes, bits, length, offset = struct.unpack_from("<BBBBHHII", data, 6 + index * 16)
        if (w or 256, h or 256, colors, reserved, planes, bits, offset) != (expected_size, expected_size, 0, 0, 1, 32, expected_offset):
            raise ValueError("Invalid ICO directory entry")
        body = data[offset:offset + length]
        if expected_size == 256:
            size, pixels = decode_png(body)
            if size != 256:
                raise ValueError("Invalid PNG-backed ICO entry")
        else:
            if struct.unpack_from("<IiiHHI", body) != (40, expected_size, expected_size * 2, 1, 32, 0):
                raise ValueError("Invalid ICO DIB header")
            mask_stride = ((expected_size + 31) // 32) * 4
            if length != 40 + expected_size * expected_size * 4 + mask_stride * expected_size:
                raise ValueError("Invalid DIB pixel/mask length")
            pixels = bytearray()
            for y in range(expected_size - 1, -1, -1):
                for x in range(expected_size):
                    p = 40 + (y * expected_size + x) * 4
                    b, g, r, a = body[p:p + 4]
                    pixels.extend((r, g, b, a))
        validate_raster(expected_size, pixels, f"ICO {expected_size}")
        expected_offset += length
    if expected_offset != len(data):
        raise ValueError("ICO trailing or truncated data")
    print("icon.ico: 10 verified 32-bit entries; sizes=" + ",".join(map(str, ICO_SIZES)) + "; DIB alpha + AND masks, 256 px PNG")

    data = (ASSETS / "icon.icns").read_bytes()
    if data[:4] != b"icns" or struct.unpack_from(">I", data, 4)[0] != len(data):
        raise ValueError("Invalid ICNS header")
    offset, chunks, toc = 8, [], b""
    while offset < len(data):
        kind, length = struct.unpack_from(">4sI", data, offset)
        if length < 8 or offset + length > len(data):
            raise ValueError("Invalid ICNS chunk length")
        payload = data[offset + 8:offset + length]
        if kind == b"TOC ":
            toc = payload
        else:
            size, pixels = decode_png(payload)
            validate_raster(size, pixels, kind.decode("ascii"))
            chunks.append((kind, size, length))
        offset += length
    if [(kind, size) for kind, size, length in chunks] != list(ICNS_SIZES):
        raise ValueError("Unexpected ICNS entries")
    if toc != b"".join(struct.pack(">4sI", kind, length) for kind, size, length in chunks):
        raise ValueError("ICNS table of contents mismatch")
    print("icon.icns: valid TOC and 11 PNG entries (16-1024 px, including Retina representations)")
    for name in ("icon.svg", "ice-mark.svg", "ice-wordmark.svg", "icon.png", "icon-mac.png", "icon.ico", "icon.icns"):
        data = (ASSETS / name).read_bytes()
        print(f"SHA256 {name} {hashlib.sha256(data).hexdigest()} ({len(data)} bytes)")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--check", action="store_true", help="Validate existing artifacts without changing any file")
    args = parser.parse_args()
    if not args.check:
        master = (ASSETS / "icon.svg").read_bytes()
        mark = (ASSETS / "ice-mark.svg").read_bytes()
        renderer = SvgRenderer()
        print("Render standard icon sizes with installed librsvg/Cairo", flush=True)
        images = {size: renderer.render(master, size) for size in sorted(set(ICO_SIZES) | {512})}
        mac_master = mac_svg(master)
        print("Render macOS icon sizes with optical padding and a restrained shadow", flush=True)
        mac_images = {size: renderer.render(mac_master, size) for size in sorted({size for _, size in ICNS_SIZES})}
        artifacts = {
            "ice-wordmark.svg": make_wordmark(mark),
            "icon.png": encode_png(512, images[512]),
            "icon-mac.png": encode_png(1024, mac_images[1024]),
            "icon.ico": make_ico(images),
            "icon.icns": make_icns(mac_images),
        }
        for name, content in artifacts.items():
            (ASSETS / name).write_bytes(content)
    validate_assets()


if __name__ == "__main__":
    main()
