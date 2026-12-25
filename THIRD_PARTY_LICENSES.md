# Third-party software Plantoir carries

Plantoir's toolchain includes software written by other people. This file
lists what is carried INSIDE the website builder or copied into a class
website, under which licence, and where the licence text travels. It was
started with #485 E1 (v1.7.0); later pieces add their own entries here
(Pyodide and KaTeX with #455 and #494; the Swift runtime inside compiled Swift programs with #493; GeoGebra with #578; PhET with #674; the two Obsidian add-ons the macOS app carries with #495). Versions and hashes are pinned in
`contracts/toolchain.json` → `pins`.

Tools the image installs only to BUILD (Node, Python, Quartz, wrangler,
the Python packages) are not listed: they are not redistributed in a
teacher's site. Fonts a site carries for its own look are described in
`support/fonts/FONT-LICENSES.md`.

## Carried into a class website when a page uses it

| What | Version | Licence | Where its licence travels |
|---|---|---|---|
| **Paged.js** — the print layout for printable pages (#454) | 0.4.3 | MIT | `static/pagedjs/LICENSE.md` beside the file |
| **Latin Modern** — the faces a printed handout is set in (#499) | Debian fonts-lmodern 2.005 | GUST Font License (an instance of the LPPL 1.3c) | `static/pagedjs/fonts/LICENSE-Latin-Modern.txt` |
| **function-plot** — draws a page's ` ```functionplot ` graphs (#485 E1) | 1.25.4 | MIT, © 2015 Mauricio Poppe | `static/function-plot/LICENSE` beside the file |
| **Inside function-plot.js** — it is one bundled file built from d3-axis, d3-color, d3-format, d3-interpolate, d3-scale, d3-selection, d3-shape and d3-zoom (ISC, © Mike Bostock), built-in-math-eval and interval-arithmetic-eval (MIT, © Mauricio Poppe) and events (MIT, © Joyent) | as bundled in function-plot 1.25.4 | ISC and MIT: each asks that its copyright and permission notice travel with copies | function-plot.js carries no notices of its own; this row is where they are named, and the ISC and MIT texts are the standard ones (the MIT text is the `LICENSE` beside the file) |
| **Pyodide** — runs a page's ` ```python run ` blocks in the student's browser (#455): `pyodide.mjs`, `pyodide.asm.mjs`, `pyodide.asm.wasm`, `pyodide-lock.json` | 314.0.7 | MPL-2.0 (Mozilla Public License 2.0), © the Pyodide contributors; unmodified, so the licence asks only that it say where the source is | `static/pyodide/README.txt` names the licence and the source (https://github.com/pyodide/pyodide/tree/314.0.7); the tarball carries no LICENSE file of its own |
| **CPython and its standard library, inside Pyodide** — `pyodide.asm.wasm` and `python_stdlib.zip` | 3.14.2, as built by Pyodide 314.0.7 | PSF License Agreement (Python Software Foundation License Version 2), with the parts of the standard library under their own permissive terms as Python ships them | Named here: neither file carries a licence text (measured: no LICENSE in `python_stdlib.zip`), and the PSF text is the standard one at https://docs.python.org/3/license.html |
| **The Swift standard library and runtime, inside each compiled Swift program** — every `static/swift-wasm/<key>.wasm` a page's ` ```swift run ` block was compiled to (#493): Embedded Swift's library (with its Unicode tables) or the full one, linked statically, and wasi-libc | Swift 6.4.0-RELEASE and its wasm SDK, as pinned in `contracts/toolchain.json` → `swiftImage` | Apache License 2.0 **with the Runtime Library Exception** (© Apple Inc. and the Swift project authors); wasi-libc is under Apache-2.0 WITH LLVM-exception, MIT and the musl licence (MIT) | The Runtime Library Exception waives the attribution requirement for programs compiled with Swift, so a site's programs carry no notice; named here so the record is complete. `static/swift/` holds only Plantoir's own code (the thread and its WASI shim) |
| **Mermaid** — draws a page's ` ```mermaid ` diagrams (#566): `mermaid.min.js`, one bundled file, unmodified; the libraries inside it carry their notices in the file itself where their authors put them | 11.4.0 | MIT, © 2014-2022 Knut Sveidqvist | `static/mermaid/LICENSE` beside the file |
| **KaTeX** — the stylesheet, copy-tex and woff2 faces a site's maths is styled and copied with, on EVERY site (#494) | 0.16.21 | MIT, © 2013-2020 Khan Academy and other contributors | `static/katex/LICENSE` beside the files |
| **GeoGebra Math Apps** — the engine a page's ` ```geogebra ` sketches run on (#578): `deployggb.js`, the `web3d` codebase and its styles, with the 83 language files left out and six exact text replacements so it loads under a published site's content security policy (`scripts/geogebra_engine.py`) | 5.4.933.1 | GeoGebra's licence (https://www.geogebra.org/license): free to use for **non-commercial** purposes, with the notice "Made with GeoGebra®" and a link to https://www.geogebra.org; language and interface files CC BY-NC-SA 4.0. The engine's code is GeoGebra's source code under the **EUPL 1.2**, and the six changes are modifications made and redistributed under the EUPL, with the notice of what changed and a pointer to GeoGebra's source (https://github.com/geogebra/geogebra) in `README.txt`; the engine used with its style and interface files stays under the non-commercial licence. A sketch uploaded to geogebra.org is CC BY-NC-SA 4.0 and is credited to its author, with links to it and the licence, wherever it is shown. **Free while Plantoir is free: if Plantoir is ever sold, contact office@geogebra.org first.** Redistributed in three places, all permitted non-commercially: plantoir.app's mirror of the zip, the Windows installer, every class site with a sketch | `static/geogebra/README.txt` names the version, the licence, the attribution, what was left out and the six changes; every sketch carries the "Made with GeoGebra®" link on the page |
| **PhET simulations** — each simulation a page's ` ```phet ` block names (#674): its all-languages web page, carried byte for byte as PhET publishes it at `static/phet/<sim>/index.html`, and its 600 px picture at `static/phet/<sim>/screenshot.png`. **Never carried by Plantoir** (not in the repository, the app, the website builder or the Windows installer): downloaded on the teacher's own computer the first time a page uses it and kept there (`keptDownloads`), at the version PhET's metadata named that day | as downloaded (gas-properties 1.1.12 measured 2026-11-13) | **CC BY-NC 4.0**, the licence each simulation file states in its own header and PhET's licensing page states (https://phet.colorado.edu/en/licensing, read 2026-11-13): free for any non-commercial use by students and educators, classroom use included, with no further permission; a copy shared must carry PhET's credit line, "as close as possible to the point of use", unmodified (translations allowed). Not for a site that is sold or carries advertising. The picture is PhET's and travels with the simulation under the same terms. A class site is the teacher's: it redistributes the copy for classroom teaching, which is the use the licence names as free | Under every card on the page, PhET's credit line word for word (`phetFences.attribution`), its licence linked; `static/phet/<sim>/ABOUT.txt` beside the copy, with the credit line, the licence and terms addresses, the version, and where and when it came from; and the simulation's own header, which states the licence |
| **BaKoMa Computer Modern TrueType fonts** — the lettering of a page's ` ```tikz ` diagrams; only the faces the site's diagrams name (#485 E1) | as shipped in node-tikzjax 1.0.5 | BaKoMa Fonts Licence, © 1994, 1995 Basil K. Malyshev: copying and distribution permitted with the notice; embedding in SVG and printing needs no notice | `static/tikz/LICENCE` beside the faces |

## Carried inside the app, written into a course on the teacher's yes

Obsidian's add-ons for diagrams and graphs (#495; on Windows #581): carried in
`Plantoir.app/Contents/Resources/obsidian-addons/<id>/` on the mac and in
`obsidian-addons\<id>\` beside `Plantoir.exe` on Windows, pinned in
`contracts/shared-rules.json` → `obsidianAddOnsForFigures.addOns`, and copied
unchanged into a course's `.obsidian/plugins/<id>/` only when the teacher has
said yes. Never in a class website (the build skips `.obsidian`).

| What | Version | Licence | Where its licence travels |
|---|---|---|---|
| **obsidian-tikzjax** — draws ` ```tikz ` fences inside Obsidian | 0.5.2 | MIT, © 2022 artisticat1. Its `main.js` embeds the TikZJax engine and TeX files (LPPL-1.3c, the node-tikzjax row below), and its `styles.css` the BaKoMa faces as `data:` URLs (the BaKoMa row above) | `LICENSE.md` beside the files, in the app and in the course |
| **obsidian-functionplot** — draws ` ```functionplot ` fences inside Obsidian | 1.2.1 | MIT, © 2022 Leonhard Masche; its `main.js` bundles function-plot (MIT, the row above) | `LICENSE` beside the files, in the app and in the course |

## Carried by plantoir.app itself

The Visualizations page (`website/pages/visualizations.html`; v1.7.0's
Interactive page, renamed by DECISIONS 41) draws a live graph and a TikZ diagram the way a class site does, so the site
carries the same files: `website/assets/function-plot.js` (function-plot
1.25.4, byte for byte the file a class site carries, with the bundled
packages named in the row above; licence in `function-plot-LICENSE.txt`
beside it) and the BaKoMa faces `cmmi10.ttf` and `cmr10.ttf` (licence in
`cm-fonts-LICENCE.txt` beside them).

GeoGebra's zip itself (`geogebra-math-apps-bundle-5-4-933-1.zip`, 33,461,640
bytes) is also served from `https://plantoir.app/mirror/geogebra/`, unchanged,
as the fallback the image build fetches when download.geogebra.org does not
answer (#578). It is filled into `site/mirror/` from a cache outside the
repository by `website/build.py` and is never committed.

## Carried inside the website builder only

| What | Version | Licence | Notes |
|---|---|---|---|
| **node-tikzjax** — draws ` ```tikz ` diagrams at build time (#485 E1) | 1.0.5 | LPPL-1.3c (a port of TikZJax by Jim Fowler, also LPPL) | Installed from `support/figures/package-lock.json` into `/opt/vendor/tikz-engine` (Windows: `runtime\vendor\tikz-engine`). Never copied into a site: a site receives only the SVG drawings it produces. |
| **The TeX distribution inside node-tikzjax** — `tex.wasm`, `core.dump` and 212 TeX files (pgf/TikZ, pgfplots, circuitikz, chemfig, tikz-cd, the AMS packages and others) | as in node-tikzjax 1.0.5 | Each file carries its own terms, chiefly the LPPL and the GPL (pgf/TikZ is dual LPPL 1.3c / GPL 2) | Unmodified, inside node-tikzjax's own `tex/tex_files.tar.gz`. |
| **node-tikzjax's dependencies** — jsdom, svgo, memfs, @prinsss/dvi2html, tar-fs and the packages under them (136 in all) | as pinned by the lockfile | MIT, ISC, BSD-2-Clause, BSD-3-Clause, Apache-2.0 (each package's own `LICENSE` sits in its folder) | Build-time only. |
| **Vega** — draws a page's statistical plots at build time (#1093): `vega.min.js`, one bundled file, unmodified | 6.4.4 | BSD-3-Clause, © 2015-2023 University of Washington Interactive Data Lab: copying and distribution permitted, with the notice | `LICENSE-vega` beside the file, in `/opt/vendor/vega` (Windows: `runtime\vendor\vega`). Never copied into a site: a site receives only the SVG drawings it produces. |
| **Vega-Lite** — turns a plot's description into the one Vega draws (#1093): `vega-lite.min.js`, unmodified, holding only its own code | 6.5.0 | BSD-3-Clause, © 2015 University of Washington Interactive Data Lab: copying and distribution permitted, with the notice | `LICENSE-vega-lite` beside the file, as Vega. |
| **Inside vega.min.js** — it is one bundled file built from the vega-* packages (BSD-3-Clause, © University of Washington Interactive Data Lab); d3-array, d3-color, d3-dispatch, d3-dsv, d3-force, d3-format, d3-geo, d3-geo-projection, d3-hierarchy, d3-interpolate, d3-path, d3-quadtree, d3-scale, d3-scale-chromatic, d3-shape, d3-time, d3-time-format, d3-timer, internmap and topojson-client (ISC, © Mike Bostock); d3-delaunay (ISC, © Observable, Inc. and Mapbox) and delaunator (ISC, © Mapbox); robust-predicates (the Unlicense, public domain); and, inside those packages, parts of d3-geo (MIT, © Charles Karney), of d3-geo-projection (MIT, © Ricky Reusser), of d3-regression, adapted in vega-regression (BSD-3-Clause, © Harry Stevens), and the ColorBrewer colours in d3-scale-chromatic (Apache-2.0, © 2002 Cynthia Brewer, Mark Harrower and The Pennsylvania State University) | as bundled in vega 6.4.4, read from the packages it declares on 2026-12-25 | BSD-3-Clause, ISC, MIT, Apache-2.0 and the Unlicense: all permit redistribution, and all but the Unlicense ask that their notice travel with copies | vega.min.js carries no notices of its own; this row is where they are named, and the texts are the standard ones (the BSD text is `LICENSE-vega` beside the file) |
| **Microsoft Visual C++ runtime** — `vcruntime140.dll` beside `runtime\node\node.exe` and beside the two native Node modules that import it (lightningcss and the Typst compiler, in `runtime\quartz\node_modules`) in the Windows installer's website builder, so they load on a PC without the Visual C++ redistributable (#965) | 14.52.37029.0, taken from Microsoft's Visual C++ v14 Redistributable for x64, 14.52.37029.0 (https://aka.ms/vc14/vc_redist.x64.exe, the download linked from https://learn.microsoft.com/en-us/cpp/windows/latest-supported-vc-redist; #1010). SHA-256 of both in `contracts/toolchain.json` → `windowsNodeVcRuntime` | The **Distributable Code** section of Microsoft's licence terms for **Visual Studio Community 2026** ("Microsoft Software License Terms, Microsoft Visual Studio Community 2026", https://visualstudio.microsoft.com/license-terms/vs2026-ga-community/). **The licence holder is Russell Gordon.** Those terms let a licensee copy and distribute the object code of code on the Distributable List (Microsoft's "Distributable Code Files for Visual Studio 2026 and later", https://learn.microsoft.com/en-us/visualstudio/releases/2026/redistribution, read 2026-11-19), which, under "Visual C++ Runtime Files", names any file in the Visual Studio `VC\redist` folder, unmodified; the same page says the Visual C++ Runtime Redistributable package is available from Microsoft's download pages, and that distribution of the package, merge modules and individual binaries obtained from those pages "is limited to licensed Visual Studio users and is subject to its license terms". The terms' own distribution requirements and restrictions are in that section | Windows only. Unmodified. Not updated by Windows Update: a new Plantoir brings a new copy. The Swift tools Plantoir fetches carry their own copies (`swiftWindows` → `trim.vcRuntime`). |

## Terms for the Microsoft Visual C++ runtime file, which only the Windows app carries

The Mac app does not carry `vcruntime140.dll`; Plantoir for Windows does (the row above). These are the terms for that file, the same words the Windows installer's Licence Agreement page shows (`windows-app/installer-licence.txt`), here so that every copy of the file travels with them: this notice is installed beside Plantoir as `THIRD_PARTY_LICENSES.txt` and carried in the portable zip.

Plantoir includes vcruntime140.dll, a file of the Microsoft Visual C++ runtime, so that its website builder works on a computer that does not have it. Microsoft licenses that file; it is not sold. The MIT License that covers Plantoir's own code does not apply to it. You may use it only as part of Plantoir. You may not copy it out of Plantoir to use it on its own, change it, or reverse engineer, decompile or disassemble it, except where the law allows it despite this limit. Microsoft and its suppliers provide it "as is", without warranty of any kind.

## Why the diagrams' engine is not in the site

TikZJax in the browser would hand every student 7.0 MB of script and 4.8 MB
of fonts to draw what the build can draw once; the site carries the drawings
and the few faces they use instead (documentation/02 and 05).
