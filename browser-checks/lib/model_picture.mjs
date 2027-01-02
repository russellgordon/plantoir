// Where a 3D model stands in the picture its canvas shows (#1237), read from
// the picture itself (the canvas's own pixels, or a screenshot of it), so the
// rendered check can tell a model that was MOVED (the same shape and size,
// somewhere else) from one that was turned (the same place, another shape) or
// zoomed (the same place, another size) without asking the viewer. Reads the
// PNG a browser's screenshot is, or its toDataURL; no packages.

import { inflateSync } from "node:zlib"

// How far a colour's channels must be, in all, from the picture's own corner
// for the pixel to be the model: the fixture's cube is orange, on paper.
const STANDS_OUT = 60

// The pixels round the edge that are never read. A canvas that starts between
// two pixels has its frame's line in its screenshot, along the top or the
// bottom, and in most colour schemes that line stands out from the paper: the
// line was then taken for the model, as wide as the picture (measured
// 2026-12-29 in the scheme Forest Moss, 64 from its paper; the stock scheme's
// is 59, which hid it).
const EDGE = 3

// { width, height, channels, pixels } of an 8-bit RGB or RGBA PNG that is not
// interlaced, which is what both engines' screenshots are, and their canvas's
// own picture. That one is see-through where nothing is drawn: it is laid on
// white, so both kinds are read by the same numbers.
export function readPng(bytes) {
  let at = 8
  let width = 0
  let height = 0
  let channels = 0
  const packed = []
  while (at < bytes.length) {
    const length = bytes.readUInt32BE(at)
    const kind = bytes.toString("latin1", at + 4, at + 8)
    const data = bytes.subarray(at + 8, at + 8 + length)
    if (kind === "IHDR") {
      width = data.readUInt32BE(0)
      height = data.readUInt32BE(4)
      channels = { 2: 3, 6: 4 }[data[9]] ?? 0
      if (data[8] !== 8 || channels === 0 || data[12] !== 0) throw new Error(`a picture of a kind this does not read (${data[8]} bits, colour ${data[9]}, interlace ${data[12]})`)
    }
    if (kind === "IDAT") packed.push(data)
    at += 12 + length
  }
  const raw = inflateSync(Buffer.concat(packed))
  const across = width * channels
  const pixels = Buffer.alloc(across * height)
  for (let row = 0; row < height; row += 1) {
    const filter = raw[row * (across + 1)]
    for (let index = 0; index < across; index += 1) {
      const here = row * across + index
      const left = index >= channels ? pixels[here - channels] : 0
      const above = row > 0 ? pixels[here - across] : 0
      const corner = row > 0 && index >= channels ? pixels[here - across - channels] : 0
      let guess = 0
      if (filter === 1) guess = left
      if (filter === 2) guess = above
      if (filter === 3) guess = (left + above) >> 1
      if (filter === 4) {
        const sum = left + above - corner
        const toLeft = Math.abs(sum - left)
        const toAbove = Math.abs(sum - above)
        const toCorner = Math.abs(sum - corner)
        guess = toLeft <= toAbove && toLeft <= toCorner ? left : toAbove <= toCorner ? above : corner
      }
      pixels[here] = (raw[row * (across + 1) + 1 + index] + guess) & 255
    }
  }
  for (let here = 0; channels === 4 && here < pixels.length; here += 4) {
    const solid = pixels[here + 3] / 255
    for (let colour = here; colour < here + 3; colour += 1) pixels[colour] = Math.round(pixels[colour] * solid + 255 * (1 - solid))
  }
  return { width, height, channels, pixels }
}

// Whether anything dark is drawn in a part of a picture ({ left, top, right,
// bottom } in its pixels): a word with ink, against one drawn with none (#577).
export function hasInk({ width, height, channels, pixels }, part) {
  const DARK = 128
  for (let y = Math.max(0, Math.floor(part.top)); y < Math.min(height, Math.ceil(part.bottom)); y += 1) {
    for (let x = Math.max(0, Math.floor(part.left)); x < Math.min(width, Math.ceil(part.right)); x += 1) {
      const here = (y * width + x) * channels
      if (pixels[here] < DARK && pixels[here + 1] < DARK && pixels[here + 2] < DARK) return true
    }
  }
  return false
}

// How far a word's ink is from what is right behind it, as the contrast of two
// colours is counted: 1 is none, 21 is black on white. Two pictures of one view,
// the words in the first and not in the second.
export function inkFromBehind(withWords, without, part) {
  const linear = (value) => (value <= 10.31 ? value / 255 / 12.92 : ((value / 255 + 0.055) / 1.055) ** 2.4)
  const light = ({ pixels }, here) => 0.2126 * linear(pixels[here]) + 0.7152 * linear(pixels[here + 1]) + 0.0722 * linear(pixels[here + 2])
  const { width, height, channels } = withWords
  let most = 1
  for (let y = Math.max(0, Math.floor(part.top)); y < Math.min(height, Math.ceil(part.bottom)); y += 1) {
    for (let x = Math.max(0, Math.floor(part.left)); x < Math.min(width, Math.ceil(part.right)); x += 1) {
      const one = light(withWords, (y * width + x) * channels)
      const two = light(without, (y * width + x) * channels)
      most = Math.max(most, (Math.max(one, two) + 0.05) / (Math.min(one, two) + 0.05))
    }
  }
  return most
}

// The model in a screenshot of its canvas: how wide and tall it is, and how
// far its middle is from the canvas's (right and down are above 0); null
// when nothing of it is in the picture.
export function modelIn(bytes) {
  const { width, height, channels, pixels } = readPng(bytes)
  // A few pixels in: the canvas's own corners are rounded off by its frame.
  const paper = (8 * width + 8) * channels
  let left = width
  let right = -1
  let top = height
  let bottom = -1
  for (let y = EDGE; y < height - EDGE; y += 1) {
    for (let x = EDGE; x < width - EDGE; x += 1) {
      // The rounded corners themselves show the page's frame.
      if ((x < 8 || x >= width - 8) && (y < 8 || y >= height - 8)) continue
      const here = (y * width + x) * channels
      const apart = Math.abs(pixels[here] - pixels[paper]) + Math.abs(pixels[here + 1] - pixels[paper + 1]) + Math.abs(pixels[here + 2] - pixels[paper + 2])
      if (apart < STANDS_OUT) continue
      left = Math.min(left, x)
      right = Math.max(right, x)
      top = Math.min(top, y)
      bottom = Math.max(bottom, y)
    }
  }
  if (right < 0) return null
  return { wide: right - left + 1, tall: bottom - top + 1, right: (left + right + 1 - width) / 2, down: (top + bottom + 1 - height) / 2 }
}

// The most of a picture that may differ from another of the same view. The
// canvas may stand between two pixels, so a page scrolled between the two
// pictures redraws the model's edges: 0.5 % of the picture (measured
// 2026-12-31, scaled one and a half times). The smallest press of a button,
// a tilt of 15 degrees, changes 4.8 %.
export const SAME_VIEW_AT_MOST = 0.015

// How far a pixel's channels must be, in all, from the other picture's to
// count: a graphics card may draw the same view a shade apart.
const DIFFERS = 30

// The share of two screenshots that differs, from 0 to 1. The same canvas may
// be a pixel wider or taller in one of them, by where it stands; any more and
// they are not pictures of one view.
export function shareApart(oneBytes, otherBytes) {
  const one = readPng(oneBytes)
  const other = readPng(otherBytes)
  if (Math.abs(one.width - other.width) > 2 || Math.abs(one.height - other.height) > 2) return 1
  const width = Math.min(one.width, other.width)
  const height = Math.min(one.height, other.height)
  let differing = 0
  for (let y = 0; y < height; y += 1) {
    for (let x = 0; x < width; x += 1) {
      const here = (y * one.width + x) * one.channels
      const there = (y * other.width + x) * other.channels
      const apart = Math.abs(one.pixels[here] - other.pixels[there]) + Math.abs(one.pixels[here + 1] - other.pixels[there + 1]) + Math.abs(one.pixels[here + 2] - other.pixels[there + 2])
      if (apart >= DIFFERS) differing += 1
    }
  }
  return differing / (width * height)
}
