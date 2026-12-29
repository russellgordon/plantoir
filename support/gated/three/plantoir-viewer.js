// A 3D model a student can turn (#691): the page's own half, laid over
// three.js in a site's static/three/ (scripts/models_engine.py). Loaded only
// when a student presses a model's button (models.inline.ts), so a page with
// models costs nothing until then.
//
// Everything it asks for is on the class website: the modules beside it, by
// relative address, and the model, by the address it is given. A GLB that
// names a file outside itself never gets here (scripts/models.py), and the
// loader below would be refused it anyway: every address but the model's own
// packed pictures (blob: and data:) is turned away.
//
// It draws only when something has changed: no running animation, nothing
// for a reader who asked for less motion to be spared.

import {
  Box3,
  Color,
  DirectionalLight,
  LoadingManager,
  Mesh,
  MeshStandardMaterial,
  PerspectiveCamera,
  PMREMGenerator,
  Scene,
  Sphere,
  WebGLRenderer,
} from "./three.module.js"
import { STLLoader } from "./STLLoader.js"
import { GLTFLoader } from "./GLTFLoader.js"
import { OrbitControls } from "./OrbitControls.js"
import { RoomEnvironment } from "./RoomEnvironment.js"
import { cameraAt, FARTHEST, fittingDistance, NEAREST, pressed, stlBytes, viewOf } from "./plantoir-view-rules.js"

const SEES = 40
// A little air round the model when it just fits.
const ROOM_ROUND_IT = 1.06

function stlModel(data, spec) {
  const geometry = new STLLoader().parse(stlBytes(data, spec.triangles))
  // Many programs leave every triangle's direction as 0 0 0, which draws
  // black: worked out from the corners instead.
  geometry.computeVertexNormals()
  const own = geometry.hasColors === true && !spec.colourAsked
  const material = new MeshStandardMaterial({
    color: own ? new Color(0xffffff) : new Color(spec.colour),
    vertexColors: own,
    roughness: 0.65,
    metalness: 0,
  })
  const model = new Mesh(geometry, material)
  // A program that prints treats Z as up; the page's up is Y.
  model.rotation.x = -Math.PI / 2
  return model
}

async function glbModel(data) {
  const manager = new LoadingManager()
  manager.setURLModifier((address) =>
    address.startsWith("blob:") || address.startsWith("data:") ? address : "data:,",
  )
  const read = await new GLTFLoader(manager).parseAsync(data, "")
  return read.scene
}

function letGo(object) {
  object.traverse((part) => {
    part.geometry?.dispose()
    const materials = Array.isArray(part.material) ? part.material : part.material ? [part.material] : []
    for (const material of materials) {
      for (const value of Object.values(material)) {
        if (value !== null && typeof value === "object" && value.isTexture) value.dispose()
      }
      material.dispose()
    }
  })
}

/**
 * Opens `data` (the model file's bytes) in `box`. `spec` is the site's own
 * record of the model (kind, triangles, colour, colourAsked, view, steps).
 * Answers {press(button), reset(), picture(), close()}; throws when the
 * browser cannot draw it, having put nothing in the box.
 */
export async function openModel(box, data, spec) {
  const model = spec.kind === "stl" ? stlModel(data, spec) : await glbModel(data)
  const scene = new Scene()
  scene.add(model)
  model.updateMatrixWorld(true)
  const bounds = new Box3().setFromObject(model)
  if (bounds.isEmpty()) {
    letGo(model)
    throw new Error("the model has nothing to show")
  }
  const ball = bounds.getBoundingSphere(new Sphere())
  model.position.sub(ball.center)
  const radius = Math.max(ball.radius, 1e-6)

  let renderer
  try {
    renderer = new WebGLRenderer({ antialias: true, alpha: true })
  } catch (error) {
    letGo(model)
    const cannot = new Error("this browser cannot draw a 3D model")
    cannot.name = "CannotDraw"
    throw cannot
  }
  renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 2))
  const canvas = renderer.domElement
  canvas.setAttribute("role", "img")
  canvas.setAttribute("aria-label", spec.description)

  // The room a model stands in: soft light from every side, so a metal part
  // is not black. Made here, once; no picture of one is fetched.
  const generator = new PMREMGenerator(renderer)
  const room = new RoomEnvironment()
  const surroundings = generator.fromScene(room, 0.04)
  scene.environment = surroundings.texture
  scene.environmentIntensity = 0.45
  room.dispose()
  generator.dispose()

  const camera = new PerspectiveCamera(SEES, 1, radius / 100, radius * 100)
  const light = new DirectionalLight(0xffffff, 1.3)
  // From over the student's left shoulder, whichever way the model is turned.
  light.position.set(-radius * 0.8, radius * 2, radius)
  camera.add(light)
  scene.add(camera)

  const draw = () => renderer.render(scene, camera)
  const controls = new OrbitControls(camera, canvas)
  controls.enableDamping = false

  let fits = 1
  const standAt = (view) => {
    const place = cameraAt(view, fits)
    controls.target.set(0, 0, 0)
    camera.position.set(place.x, place.y, place.z)
    controls.update()
    draw()
  }
  const lay = (keep) => {
    const width = Math.max(1, box.clientWidth)
    const height = Math.max(1, box.clientHeight)
    const view = keep ? viewOf(camera.position.clone().sub(controls.target), fits) : spec.view
    const across = controls.target.clone()
    fits = fittingDistance(radius * ROOM_ROUND_IT, SEES, width, height)
    controls.minDistance = fits * NEAREST
    controls.maxDistance = fits * FARTHEST
    renderer.setSize(width, height)
    camera.aspect = width / height
    camera.updateProjectionMatrix()
    if (!keep) {
      standAt(view)
      return
    }
    const place = cameraAt(view, fits)
    camera.position.set(place.x, place.y, place.z).add(across)
    controls.update()
    draw()
  }

  box.appendChild(canvas)
  lay(false)
  controls.addEventListener("change", draw)
  // A wheel over the model scrolls the page, as it does over a picture; two
  // fingers pinching on a trackpad (which a browser reports as a wheel with
  // Control held) and on a touch screen zoom the model.
  const wheel = (event) => {
    if (!event.ctrlKey) event.stopImmediatePropagation()
  }
  box.addEventListener("wheel", wheel, { capture: true, passive: true })
  // A tablet that put the page away may take the drawing with it.
  canvas.addEventListener("webglcontextrestored", draw)
  const resized = new ResizeObserver(() => lay(true))
  resized.observe(box)

  return {
    press(button) {
      const from = camera.position.clone().sub(controls.target)
      const view = pressed(viewOf(from, fits), button, spec.steps)
      const place = cameraAt(view, fits)
      camera.position.set(place.x, place.y, place.z).add(controls.target)
      controls.update()
      draw()
    },
    reset() {
      standAt(spec.view)
    },
    // The model as it stands, for paper: drawn and read in one go, because a
    // browser empties the drawing once it is shown.
    picture() {
      draw()
      return canvas.toDataURL("image/png")
    },
    close() {
      resized.disconnect()
      box.removeEventListener("wheel", wheel, { capture: true })
      controls.dispose()
      letGo(model)
      surroundings.dispose()
      renderer.dispose()
      renderer.forceContextLoss()
      canvas.remove()
    },
  }
}
