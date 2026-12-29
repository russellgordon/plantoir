// The arithmetic of a 3D model's view (#691): no three.js, no page, so
// scripts/test_models.py runs it in Node against the contract's cases
// (contracts/shared-rules.json -> modelFences.view, modelFences.stl).
//
// A view is { azimuth, elevation, distance }: azimuth in degrees round the
// model (0 looks from the front, 90 from the model's right), elevation in
// degrees above it (below 0 looks from underneath), and distance as a multiple of the
// distance at which the whole model just fits.

// Straight up and straight down have no "left", so the camera stops short.
export const STEEPEST = 89
export const NEAREST = 0.2
export const FARTHEST = 6

function between(value, least, most) {
  return Math.min(most, Math.max(least, value))
}

// One press of a button: `button` is one of turnLeft, turnRight, tiltUp,
// tiltDown, zoomIn, zoomOut. The MODEL turns the way the button says, so the
// camera goes the other way. `steps` is the contract's {turn, tilt, zoom}.
export function pressed(view, button, steps) {
  const next = { ...view }
  if (button === "turnLeft") next.azimuth += steps.turn
  if (button === "turnRight") next.azimuth -= steps.turn
  if (button === "tiltUp") next.elevation -= steps.tilt
  if (button === "tiltDown") next.elevation += steps.tilt
  if (button === "zoomIn") next.distance /= steps.zoom
  if (button === "zoomOut") next.distance *= steps.zoom
  next.azimuth = ((next.azimuth % 360) + 360) % 360
  next.elevation = between(next.elevation, -STEEPEST, STEEPEST)
  next.distance = between(next.distance, NEAREST, FARTHEST)
  return next
}

// Where the camera stands for a view of a model whose middle is at the
// origin, `fits` being the distance at which it just fits.
export function cameraAt(view, fits) {
  const azimuth = (view.azimuth * Math.PI) / 180
  const elevation = (between(view.elevation, -STEEPEST, STEEPEST) * Math.PI) / 180
  const far = fits * view.distance
  return {
    x: far * Math.cos(elevation) * Math.sin(azimuth),
    y: far * Math.sin(elevation),
    z: far * Math.cos(elevation) * Math.cos(azimuth),
  }
}

// The view a camera stands at: cameraAt, the other way round.
export function viewOf(camera, fits) {
  const far = Math.hypot(camera.x, camera.y, camera.z)
  const azimuth = (Math.atan2(camera.x, camera.z) * 180) / Math.PI
  return {
    azimuth: (azimuth + 360) % 360,
    elevation: far === 0 ? 0 : (Math.asin(between(camera.y / far, -1, 1)) * 180) / Math.PI,
    distance: fits === 0 ? 1 : far / fits,
  }
}

// The distance at which a ball of `radius` just fits a picture `width` by
// `height`, for a camera that sees `degrees` from top to bottom.
export function fittingDistance(radius, degrees, width, height) {
  const upright = (degrees * Math.PI) / 360
  const across = Math.atan(Math.tan(upright) * (width / Math.max(1, height)))
  return radius / Math.sin(Math.min(upright, across))
}

// The bytes the STL reader is given. The build has read the file and knows
// it to be the binary kind with this many triangles (`triangles`), or the
// text kind (null). Many programs begin a BINARY file with the word "solid",
// the text kind's own first word, and add bytes after the last triangle; the
// reader tells the two apart by the exact length first, so it is given
// exactly the triangles and nothing after them.
export function stlBytes(data, triangles) {
  if (triangles === null || triangles === undefined) return data
  const length = 84 + 50 * triangles
  return data.byteLength > length ? data.slice(0, length) : data
}
