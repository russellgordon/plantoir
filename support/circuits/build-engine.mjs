// The simulator's program as the few files a class website serves (#487):
//
//   node build-engine.mjs <the source's ts folder> <out folder> <a node_modules with esbuild>
//
// Run by scripts/circuit_engine.py, never by itself. The bundler is the one
// Quartz already builds every class website with (its own node_modules), so
// nothing new is downloaded on either platform.
//
// ONE file, not the many the author's own build splits off: the simulator
// waits at its top level for its languages, and a program split in pieces can
// stand waiting for itself there. KiCad's symbols (0.5 MB, for one command of
// the File menu) are the one exception, a file of their own fetched when that
// command is chosen; they hold nothing but data, so nothing can wait on them.
import { createRequire } from "node:module"
import { join } from "node:path"

const [source, out, modules] = process.argv.slice(2)
if (!modules) {
  console.error("Usage: node build-engine.mjs <ts folder> <out folder> <node_modules>")
  process.exit(2)
}
const esbuild = createRequire(join(modules, "nothing.js"))("esbuild")

const shared = {
  bundle: true,
  format: "esm",
  target: "es2022",
  charset: "utf8",
  minify: true,
  // The simulator finds its parts by their classes' names as it runs.
  keepNames: true,
  define: { "import.meta.env.PROD": "false", "import.meta.env.DEV": "false" },
  logLevel: "error",
  absWorkingDir: source,
}

await esbuild.build({
  ...shared,
  entryPoints: [join(source, "main.ts")],
  outfile: join(out, "circuitjs.js"),
  alias: { "lz-string": join(source, "..", "war", "lz-string.min.js") },
  banner: {
    js:
      "/* CircuitJS1, a circuit simulator by Paul Falstad and Iain Sharp. GNU General Public License, " +
      "version 2 or later: COPYING.txt. Changed for Plantoir: README.txt. Its source: source.zip. */",
  },
  plugins: [
    {
      name: "kicad-symbols-stay-apart",
      setup(build) {
        build.onResolve({ filter: /\/KicadSymbols$/ }, () => ({ path: "./kicad-symbols.js", external: true }))
      },
    },
  ],
})

await esbuild.build({
  ...shared,
  entryPoints: [join(source, "KicadSymbols.ts")],
  outfile: join(out, "kicad-symbols.js"),
  banner: {
    js:
      "/* Symbols from the KiCad libraries, CC-BY-SA 4.0 with an exception for designs that use them: " +
      "https://www.kicad.org/libraries/license/ */",
  },
})
