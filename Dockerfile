# Use a slim Node+Python base image
#
# PINNED BY DIGEST (the multi-architecture index, so arm64 and amd64 Macs and
# PCs each get their own image from the one line), decided with #334 on
# 2026-09-26. The tag alone moves under us: teachers who built at different
# times held different Debian and Python patch releases, and a build could
# change beneath a teacher with no change to this recipe at all. This digest
# is the one this recipe was measured and verified on - Python 3.11.15,
# Debian 13 (trixie), built 2026-08-05 - and the one BuildKit already resolved
# for every build since, so pinning it re-downloads nothing for a Mac that
# has it. The cost is that the packages the BASE ITSELF installed keep their
# security fixes only until someone bumps it: `docker buildx imagetools
# inspect python:3.11-slim` names the current index digest; bump it
# deliberately, and run verify.sh. A package an apt line below NAMES comes
# from Debian's live trixie-security instead, but only when that line's layer
# is rebuilt - which a cached layer never is. Debian's security updates are
# the ones that cannot wait for either, so they have a late layer of their
# own (#639, #714, below the tikz engine): every package trixie-security has
# a newer version of, with floors on the certificate store, libbrotli1 and
# libssl3t64.
FROM python:3.11-slim@sha256:90744cff8f32887f075c47d747a173ff333e9e98801667af93c357fa9f5e28ff

# Python packages: frontmatter parsing, and Pillow to draw each
# section's social sharing card.
#
# PINNED, and python-frontmatter's own PyYAML is pinned with it, because
# whether a teacher's page reaches their students is decided by what PyYAML
# makes of the line they typed. `publish: no` hides a page ONLY because PyYAML
# reads YAML 1.1's spellings of no as the boolean false; PyYAML 7 is expected
# to move to YAML 1.2, where `no` is the string "no" and that same page would
# be published. Both apps and `contracts/file-formats.json` ->
# `pageVisibility.readingCases` now state the 1.1 table as fact, so an
# unpinned upgrade would flip real pages in a teacher's course with nothing
# failing anywhere. These are the versions the image already had on
# 2026-09-18, read off `pip freeze` rather than chosen — so the pin changes
# nothing about what is installed today.
RUN pip install python-frontmatter==1.3.0 PyYAML==6.0.3 Pillow==12.3.0

# Install Node.js (needed for Quartz) and other tools (incl. dos2unix)
# fonts-noto-color-emoji: the colour emoji drawn onto social cards.
#
# Node 22.23.4, PINNED EXACTLY (#640, v1.9.0). Node 20 has been end-of-life
# since 2026-04-30, and an unpinned `setup_20.x` let the image and Windows'
# runtime drift to different patch releases (#636). An `=` pin is safe here,
# unlike the certificate store's floor below: NodeSource keeps its history
# (measured 2026-10-23, every 22.x from 22.5.0 on arm64, back past 22.22.0 on
# amd64), so this line does not break a first build the day 22.23.5 ships.
# `setup_22.x` pins NodeSource above Debian (Pin-Priority 600), so the version
# resolves from NodeSource. Quartz v4.5.0 was revalidated on it: an identical
# npm tree, and the same 336 files for the EXC2O example as on Node 20.
# Node 22 is itself end-of-life on 2027-04-30, so Quartz 5 (#512) or Node 24
# has to land before then. contracts/toolchain.json -> pins -> node and
# documentation/02 -> "Node 22 (#640)" carry what was measured and rejected.
RUN apt-get update && apt-get install -y curl git lsof dos2unix fonts-noto-color-emoji rsync \
    && curl -fsSL https://deb.nodesource.com/setup_22.x | bash - \
    && apt-get install -y nodejs=22.23.4-1nodesource1 \
    && apt-get clean && rm -rf /var/lib/apt/lists/*

# Clone Quartz v4.5.0 into /opt/quartz
#
# Depth 1 (#334): the tag's one commit, not Quartz's whole history. Measured
# 2026-09-26, per container on this Mac: 2.3 MB against 42.0 MB, which is
# ~40 MB off every new teacher's ~382 MB first download, and 38 MB less .git
# that build_site.py stages into EVERY section's output folder at its first
# build. Nothing reads Quartz's history: build_site.py already takes "git"
# out of CreatedModifiedDate's priority, and the one-commit clone is still a
# repository.
WORKDIR /opt
RUN git clone --depth 1 --branch v4.5.0 https://github.com/jackyzha0/quartz.git quartz

# Pre-install dependencies inside the image so npm install does not run over slow 9P mounts
#
# Five packages are moved past the versions v4.5.0's lockfile names (#1066,
# #1119, #667), four
# because npm audit found high and critical advisories in those versions:
# ws, Quartz's own dependency (^8.18.1, locked 8.18.1), to exactly 8.23.4
# (GHSA-37g9-w4hg-h9qr, fixed in 8.23.0, and four more of 2026-12-30, the
# last two fixed in 8.23.4), and cross-spawn, under
# foreground-child (^7.0.0, locked 7.0.6), to exactly 7.1.2 by an override
# (GHSA-ghv9-86vm-4v8m, GHSA-m6qr-m48x-3xhh, GHSA-w3gc-668g-rf8f, fixed in
# 7.1.1). Those two are in range of what asks for them, so nothing else in the
# tree moves for them. The third is parse5 (locked 7.1.2), to exactly 8.1.1 by
# an override (GHSA-wp8c-jm64-5g84, fixed only in 8.1.1; #1119). That one is
# OUT of the ^7 its three users ask for, and brings entities 9 with it. The
# fourth, hast-util-raw (locked 9.0.1), to exactly 9.2.2 by an override, has no
# advisory: it is the package that turns the HTML in a teacher's page into the
# site's, it drives parse5 from the inside, and 9.0.1 with parse5 8 stops the
# whole build on a <div> followed by words and a list, or drops words. The two
# move TOGETHER or not at all; scripts/test_raw_html_pages.py builds such
# pages in this image. Not 9.2.1, the oldest that asks for parse5 8.1: it
# drops a "<" that ends a piece of HTML. What changes in a built site:
# documentation/02-docker-image.md, "Re-run 2026-12-23 for #1119".
# The fifth is js-yaml (GHSA-2xrw-5p2q-h55j, #667), in the tree twice, each
# moved inside the range that asks for it: Quartz's own (^4.1.0, locked 4.1.0),
# to exactly 4.3.3, and gray-matter's (^3.13.1, locked 3.14.1), to exactly
# 3.15.3 by an override.
# Each version has its own `npm ls`, which fails the image build if
# that package resolves another version: one `npm ls` naming both exits 0
# when EITHER matches (npm's ls fails only when no argument matches), so it
# would let one of them drift unnoticed (#1066 review).
RUN cd /opt/quartz \
 && npm pkg set dependencies.ws=8.23.4 dependencies.js-yaml=4.3.3 overrides.cross-spawn=7.1.2 overrides.gray-matter.js-yaml=3.15.3 overrides.parse5=8.1.1 overrides.hast-util-raw=9.2.2 \
 && npm install --no-audit \
 && npm ls ws@8.23.4 \
 && npm ls js-yaml@4.3.3 \
 && npm ls js-yaml@3.15.3 \
 && npm ls cross-spawn@7.1.2 \
 && npm ls parse5@8.1.1 \
 && npm ls hast-util-raw@9.2.2 \
 && npm cache clean --force

# KaTeX 0.16.21 is what Quartz's lockfile installs and renders every formula
# with; since #494 every site also carries ITS stylesheet, copy-tex and woff2
# faces (build_site.install_katex_assets copies them from here), instead of
# linking 0.16.11's from cdn.jsdelivr.net. This fails the image build if the
# lockfile ever resolves another version (measured: npm ls katex@0.16.22
# exits 1), so the pin in contracts/toolchain.json cannot drift unnoticed.
RUN cd /opt/quartz && npm ls katex@0.16.21

# Paged.js, the print layout for pages whose settings say `printable: true`
# (#454). Into /opt/vendor, NOT into the Quartz scaffold's static/: a site
# carries it only when one of its pages asks for it (build_site.py copies it
# into that section's quartz/static then, and takes it out again when no page
# does), so a course that never prints ships none of its 502,617 bytes.
# Fetched from the npm registry by exact version and checked against the
# tarball's SHA-256, so a changed upload fails the image build rather than
# reaching a teacher; contracts/toolchain.json -> pins carries the why. MIT
# licensed; the licence travels beside the file.
RUN curl -fsSL -o /tmp/pagedjs.tgz https://registry.npmjs.org/pagedjs/-/pagedjs-0.4.3.tgz \
 && echo "a79baaa94d15cf952e6327950fa886ba7533bdce92194b677d9d1b4cce6c17c5  /tmp/pagedjs.tgz" | sha256sum -c - \
 && mkdir -p /tmp/pagedjs /opt/vendor/pagedjs \
 && tar -xzf /tmp/pagedjs.tgz -C /tmp/pagedjs package/dist/paged.min.js package/LICENSE.md \
 && cp /tmp/pagedjs/package/dist/paged.min.js /tmp/pagedjs/package/LICENSE.md /opt/vendor/pagedjs/ \
 && rm -rf /tmp/pagedjs /tmp/pagedjs.tgz

# Latin Modern, the faces a printed handout is set in (#499: the look of the
# teacher's LaTeX handouts, 11pt article with lmodern). Six faces, 631,940
# bytes, beside Paged.js so the same gate carries them: a site holds them only
# when a page asks to print, and a browser fetches them only when it prints.
# From Debian's own fonts-lmodern (2.005), through the same apt as every other
# package here, rather than a download from the font's home page: a font host
# that is down must never stop a teacher's first build. The package is taken
# out again once the six files are copied; its copyright file, which carries
# the GUST Font License, travels with them. The files are UNMODIFIED - the
# licence asks that a changed font be renamed, and woff2 (283,148 bytes for
# the six, measured) would be a change. Their SHA-256s are pinned in
# contracts/toolchain.json and checked by verify.sh, not here, so a Debian
# point release that touched them shows up in a check rather than failing a
# teacher's build.
RUN apt-get update && apt-get install -y --no-install-recommends fonts-lmodern \
 && mkdir -p /opt/vendor/pagedjs/fonts \
 && cd /usr/share/texmf/fonts/opentype/public/lm \
 && cp lmroman10-regular.otf lmroman10-bold.otf lmroman10-italic.otf lmroman10-bolditalic.otf \
       lmsans10-bold.otf lmmono10-regular.otf /opt/vendor/pagedjs/fonts/ \
 && cp /usr/share/doc/fonts-lmodern/copyright /opt/vendor/pagedjs/fonts/LICENSE-Latin-Modern.txt \
 && apt-get purge -y fonts-lmodern && apt-get autoremove -y && apt-get clean && rm -rf /var/lib/apt/lists/*

# Graphs drawn from a page's ```functionplot fence (#485 E1): function-plot
# 1.25.4, the evaluator and drawing code the site's own script calls in the
# student's browser. Into /opt/vendor beside Paged.js, under the same gate: a
# section's site carries it (static/function-plot) only while a page students
# can see has a graph that can be drawn, so a course without graphs ships none
# of its 202,953 bytes. The build ALSO checks every graph with this very file
# (support/figures/plantoir-figures.mjs), so a graph the site would refuse is
# reported before it reaches a student. Fetched by exact version and checked
# against the tarball's SHA-256, like Paged.js; contracts/toolchain.json ->
# pins carries the why. MIT; the licence travels beside the file.
RUN curl -fsSL -o /tmp/function-plot.tgz https://registry.npmjs.org/function-plot/-/function-plot-1.25.4.tgz \
 && echo "33974ca53165365f585601f3e304e882107b44aa8a360d0b2b089ab9daf24a77  /tmp/function-plot.tgz" | sha256sum -c - \
 && mkdir -p /tmp/function-plot /opt/vendor/function-plot \
 && tar -xzf /tmp/function-plot.tgz -C /tmp/function-plot package/dist/function-plot.js package/LICENSE \
 && cp /tmp/function-plot/package/dist/function-plot.js /tmp/function-plot/package/LICENSE /opt/vendor/function-plot/ \
 && rm -rf /tmp/function-plot /tmp/function-plot.tgz

# Python that runs in the student's browser, for a page's ```python run
# blocks (#455): Pyodide 314.0.7, CPython 3.14.2 compiled to WebAssembly.
# Into /opt/vendor beside the other engines, under the same gate: a section's
# site carries it (static/pyodide, with support/gated/pyodide/plantoir-worker.js
# laid over it) only while a page students can see opts in with a runnable
# block, so a course without one ships none of its 13,531,207 bytes. The core
# tarball is fetched by exact version and checked against its SHA-256; five of
# its files are kept - pyodide.mjs (the module a module worker imports: #455
# review B1), pyodide.asm.mjs, pyodide.asm.wasm, python_stdlib.zip and
# pyodide-lock.json - with a README naming the licence, MPL-2.0 (the tarball
# carries no LICENSE file). `python3 -m tarfile`, because the slim base has no
# bzip2. Before the tikz-engine COPY, so editing a script never downloads it
# again; contracts/toolchain.json -> pins carries the why.
RUN curl -fsSL -o /tmp/pyc.tar.bz2 https://github.com/pyodide/pyodide/releases/download/314.0.7/pyodide-core-314.0.7.tar.bz2 \
 && echo "2abdcc2e35208af406e07724cffa85bc582ced97e9028383ecf5462541393f95  /tmp/pyc.tar.bz2" | sha256sum -c - \
 && python3 -m tarfile -e /tmp/pyc.tar.bz2 /tmp/pyx && mkdir -p /opt/vendor/pyodide \
 && cd /tmp/pyx/pyodide \
 && cp pyodide.mjs pyodide.asm.mjs pyodide.asm.wasm python_stdlib.zip pyodide-lock.json /opt/vendor/pyodide/ \
 && printf 'Pyodide 314.0.7 (MPL-2.0). Source: https://github.com/pyodide/pyodide/tree/314.0.7\n' > /opt/vendor/pyodide/README.txt \
 && rm -rf /tmp/pyx /tmp/pyc.tar.bz2

# TikZ diagrams drawn at BUILD time from a page's ```tikz fence (#485 E1):
# node-tikzjax 1.0.5, whose TeX engine (tex.wasm, core.dump and all 212 TeX
# files) is byte for byte the one the Obsidian TikZJax plugin carries, so a
# fence draws the same picture in Obsidian and on the site and students
# download no engine at all. Installed from the LOCKFILE beside its
# package.json, which pins every one of the 136 packages under it - load-
# bearing, because node-tikzjax itself floats jsdom ^23, svgo ^3 and memfs
# ^4, and svgo shapes the drawing. About 39 MB, 5,306 files. Its package.json
# overrides parse5 and domutils past their December 2026 advisories (#1119).
# Into its own folder, /opt/vendor/tikz-engine, NOT into Quartz's
# node_modules (hoisting could move Quartz's own versions) and NOT named
# `tikz`, which is the name of a site's FONTS folder: this one is never copied
# into a site. Before the patches and scripts below, so editing a script
# never downloads it again. LPPL-1.3c; THIRD_PARTY_LICENSES.md.
COPY support/figures/package.json support/figures/package-lock.json /opt/vendor/tikz-engine/
RUN cd /opt/vendor/tikz-engine \
 && npm ci --omit=dev --no-audit --no-fund \
 && npm ls node-tikzjax@1.0.5 \
 && npm cache clean --force

# Debian's security updates (#714), and the three floors under them.
#
# The base's packages are frozen at its digest, and the apt line above is
# cached on every Mac that has built before, so neither ever takes a fix
# Debian publishes later. This layer does: every package for which
# trixie-security (already in the base's sources) has a newer version than
# the image - 15 of them on 2026-10-31, 22.6 MB, among them libssl3t64
# 3.5.6 -> 3.5.7 (the TLS under every Netlify publish and deploy.py's own
# Cloudflare calls) and libbrotli1 1.1.0-2+b7 -> +deb13u1 (CVE-2026-111497,
# in CISA's KEV since 2026-10-27; curl links it, and GeoGebra's download
# below runs on it). The three floored packages are ALSO named, so they are taken from
# whichever archive has the newer version: the selector keeps a package only
# when its candidate is labelled Debian-Security, and a point release that
# ships a newer stable-only version would otherwise leave one at the base's
# copy and fail the floor on every first build.
#
# Debian's certificate store, at least 20250419+deb13u1 (#639): the version
# that stops trusting "AAA Certificate Services" (Comodo) and "emSign ECC Root
# CA - G3" (eMudhra), the roots above the intermediates compromised in
# October 2026. Python's urllib trusts this store, and OpenSSL checks no
# revocation, so distrusting the roots is the protection.
#
# FLOORS, not `=` pins: Debian's security archive serves only its newest
# version, so an exact pin would break every first build the day the next
# one ships, and a later version only carries more fixes. Each floor is
# written in this line, so raising one re-runs the layer, and a package older
# than its floor fails the build rather than shipping. REJECTED: a full
# `apt-get upgrade` (25 packages, 57.6 MB, six more fixes from the 13.7 point
# release), because it would move nodejs off its exact pin the day NodeSource
# ships 22.23.5 - those fixes come with the next base-digest bump instead;
# and this layer at the top of the file, which would re-run the clone and
# every download above for a cached Mac, for packages none of them need.
# Its own layer, late, so a teacher who has built before re-runs only this
# (seconds), not apt, Quartz and npm (~330 MB). verify.sh checks every floor
# and the store's subjects; contracts/toolchain.json -> pins ->
# caCertificates, libbrotli1, libssl3t64 and documentation/02 -> "Debian's
# security updates (#714)" carry why.
RUN apt-get update \
 && apt-get install -y --no-install-recommends --only-upgrade \
      $(apt-get -s upgrade | awk '/^Inst / && /Debian-Security/ {print $2}') \
      libbrotli1 libssl3t64 openssl \
 && apt-get install -y --no-install-recommends ca-certificates \
 && dpkg --compare-versions "$(dpkg-query -W -f='${Version}' ca-certificates)" ge 20250419+deb13u1 \
 && dpkg --compare-versions "$(dpkg-query -W -f='${Version}' libbrotli1)" ge 1.1.0-2+deb13u1 \
 && dpkg --compare-versions "$(dpkg-query -W -f='${Version}' libssl3t64)" ge 3.5.7-1~deb13u3 \
 && apt-get clean && rm -rf /var/lib/apt/lists/*

# GeoGebra (#578): the engine a class site's ```geogebra sketches run on,
# GeoGebra Math Apps 5.4.933.1, prepared into /opt/vendor/geogebra beside the
# other engines and under the same gate - a section's site carries it
# (static/geogebra, 27 MB) only while a page students can see has a sketch.
# scripts/geogebra_engine.py is the ONE recipe (Windows runs it too): it checks
# the zip's SHA-256 again, keeps the web3d codebase, leaves out the 83 language
# files, and makes six exact text replacements so the engine loads under a
# published site's content security policy - each must match exactly once or
# the build fails here, never on a teacher's page. download.geogebra.org is
# FLAKY (4 of 8 connections timed out, 2026-10-23) and keeps no old versions,
# so the download is retried, then fetched from the SAME zip attached to a
# release of this repository on GitHub (#1231), then from plantoir.app's mirror
# of it (last, #1273: its bandwidth is limited), and checked against the same
# SHA-256 whichever answered: an address that gives any other file is passed
# over like one that did not answer. Late, its own layer, after the certificate store it downloads
# through; the recipe is copied to /tmp only (never baked), so editing any
# other script never downloads it again.
# Non-commercial licence with attribution; contracts/toolchain.json -> pins ->
# geogebra and THIRD_PARTY_LICENSES.md carry the why.
ARG GEOGEBRA_VERSION=5.4.933.1
ARG GEOGEBRA_URL=https://download.geogebra.org/installers/5.4/geogebra-math-apps-bundle-5-4-933-1.zip
ARG GEOGEBRA_GITHUB=https://github.com/russellgordon/plantoir/releases/download/mirror-geogebra-5.4.933.1/geogebra-math-apps-bundle-5-4-933-1.zip
ARG GEOGEBRA_MIRROR=https://plantoir.app/mirror/geogebra/geogebra-math-apps-bundle-5-4-933-1.zip
COPY scripts/geogebra_engine.py /tmp/geogebra_engine.py
RUN test "$(python3 /tmp/geogebra_engine.py version)" = "$GEOGEBRA_VERSION" \
 && for address in "$GEOGEBRA_URL" "$GEOGEBRA_GITHUB" "$GEOGEBRA_MIRROR"; do \
      if curl -fsSL --retry 6 --retry-all-errors --retry-delay 5 --connect-timeout 30 --speed-limit 1024 --speed-time 60 -o /tmp/ggb.zip "$address" \
         && echo "409095947e065bce5bde20b8a6d56a60e2b3cb3cce6947e817a802513515ec0c  /tmp/ggb.zip" | sha256sum -c -; then break; fi; \
      echo "$address did not give GeoGebra's pinned file"; \
      rm -f /tmp/ggb.zip; \
    done \
 && test -f /tmp/ggb.zip \
 && python3 /tmp/geogebra_engine.py adapt /tmp/ggb.zip /opt/vendor/geogebra \
 && rm -f /tmp/ggb.zip /tmp/geogebra_engine.py

# CircuitJS1 (#487): the circuit simulator a class site's ```circuit blocks
# run on, built from its source at one commit into /opt/vendor/circuitjs, and
# carried by a section's site (static/circuitjs, 4.9 MB; about 0.4 MB to open
# a circuit) only while a page students can see has a circuit.
# scripts/circuit_engine.py is the ONE recipe (Windows runs it too): it checks
# the source's SHA-256 again, makes each of its changes exactly once or stops
# here, builds with the esbuild Quartz already carries, and puts the licence,
# what was changed and the whole changed source beside the program (GNU GPL 2
# or later). GitHub makes the source's file when it is asked for one, and has
# never promised the same bytes for ever, so a file attached to a release of
# this repository and plantoir.app's mirror are the second and third addresses.
# Those two hold Plantoir's own copy of the source, without the author's icon
# font (ruling 315.1), so each address has its own SHA-256; the simulator made
# from either file is the same.
ARG CIRCUITJS_COMMIT=602b43ac2c3b17ca7afcd6a2649ead84bec6054f
ARG CIRCUITJS_SHA256=95e78ab10cf8fa1401983dd11cab4bd3038c239627c9eff2573360a369062400
ARG CIRCUITJS_COPY_SHA256=88e53de4bb4e257c456e10959600e1de4641ab9d6051ac3872630306a92e3ab0
ARG CIRCUITJS_URL=https://codeload.github.com/pfalstad/circuitjs1/tar.gz/602b43ac2c3b17ca7afcd6a2649ead84bec6054f
ARG CIRCUITJS_GITHUB=https://github.com/russellgordon/plantoir/releases/download/mirror-circuitjs-602b43ac2c3b17ca7afcd6a2649ead84bec6054f/circuitjs1-602b43ac2c3b17ca7afcd6a2649ead84bec6054f-no-icon-font.tar.gz
ARG CIRCUITJS_MIRROR=https://plantoir.app/mirror/circuitjs/circuitjs1-602b43ac2c3b17ca7afcd6a2649ead84bec6054f-no-icon-font.tar.gz
COPY scripts/circuit_engine.py /tmp/circuit_engine.py
COPY support/circuits /tmp/circuits
RUN test "$(python3 /tmp/circuit_engine.py version)" = "$CIRCUITJS_COMMIT" \
 && for source in "$CIRCUITJS_SHA256 $CIRCUITJS_URL" "$CIRCUITJS_COPY_SHA256 $CIRCUITJS_GITHUB" "$CIRCUITJS_COPY_SHA256 $CIRCUITJS_MIRROR"; do \
      address="${source#* }"; \
      if curl -fsSL --retry 6 --retry-all-errors --retry-delay 5 --connect-timeout 30 --speed-limit 1024 --speed-time 60 -o /tmp/circuitjs.tar.gz "$address" \
         && echo "${source%% *}  /tmp/circuitjs.tar.gz" | sha256sum -c -; then break; fi; \
      echo "$address did not give the circuit simulator's pinned source"; \
      rm -f /tmp/circuitjs.tar.gz; \
    done \
 && test -f /tmp/circuitjs.tar.gz \
 && python3 /tmp/circuit_engine.py adapt /tmp/circuitjs.tar.gz /opt/vendor/circuitjs /tmp/circuits /opt/quartz/node_modules \
 && rm -rf /tmp/circuitjs.tar.gz /tmp/circuit_engine.py /tmp/circuits

# Mermaid 11.4.0 (#566): what draws a page's ```mermaid diagrams in the
# student's browser, the version Quartz v4.5.0 used to import from
# cdnjs.cloudflare.com on every page with one. Into /opt/vendor beside the
# other engines, under the same gate: a section's site carries it
# (static/mermaid, 2,571,838 bytes) only while a page students can see has a
# diagram. The package's one-file build, not its 64 modules: a school's own web
# server may not send a .mjs file as JavaScript. Fetched by exact version and
# checked against the tarball's SHA-256; contracts/toolchain.json -> pins ->
# mermaid carries the why. Quartz's own node_modules has no mermaid. MIT; the
# licence travels beside the file. Late, its own layer, so a teacher who has
# built before does not download the layers above again.
RUN curl -fsSL -o /tmp/mermaid.tgz https://registry.npmjs.org/mermaid/-/mermaid-11.4.0.tgz \
 && echo "26f7d5d5498cd889b32f911349b3772d517d99cb7c021f6a9cadca0d19f20e12  /tmp/mermaid.tgz" | sha256sum -c - \
 && mkdir -p /tmp/mermaid /opt/vendor/mermaid \
 && tar -xzf /tmp/mermaid.tgz -C /tmp/mermaid package/dist/mermaid.min.js package/LICENSE \
 && cp /tmp/mermaid/package/dist/mermaid.min.js /tmp/mermaid/package/LICENSE /opt/vendor/mermaid/ \
 && rm -rf /tmp/mermaid /tmp/mermaid.tgz

# three.js 0.188.0 (#691): lets a student turn a 3D model on a page. Into
# /opt/vendor beside the other engines, under the same gate: a section's site
# carries it (static/three, 2.4 MB, about 0.49 MB as a browser fetches it) only
# while a page students can see has a model. scripts/models_engine.py is the
# ONE recipe (Windows runs it too): it checks the tarball's SHA-256 again, keeps
# eight of its modules and the licence, and makes each address they import each
# other by the file beside it. contracts/toolchain.json -> pins -> three carries
# the why. MIT. Late, its own layer; the recipe is copied to /tmp only.
COPY scripts/models_engine.py /tmp/models_engine.py
RUN test "$(python3 /tmp/models_engine.py version)" = "0.188.0" \
 && curl -fsSL -o /tmp/three.tgz https://registry.npmjs.org/three/-/three-0.188.0.tgz \
 && echo "6a831e501974e52888e996ef7f02dd6e4d964e469717f3171249a14049d8b8d9  /tmp/three.tgz" | sha256sum -c - \
 && python3 /tmp/models_engine.py adapt /tmp/three.tgz /opt/vendor/three \
 && rm -f /tmp/three.tgz /tmp/models_engine.py

# Vega 6.4.4 and Vega-Lite 6.5.0 (#1093): what draws a page's statistical plots
# while the site is made, so a student's browser is sent a finished drawing and
# never the engine. One minified file of each (786,203 bytes together), not the
# npm packages with everything under them (23 MB): the two files need nothing
# else, no browser and no canvas. Fetched by exact version and checked against
# each tarball's SHA-256; contracts/toolchain.json -> pins -> vega and vegaLite
# carry the why. NEVER copied into a site. BSD-3-Clause, each licence beside the
# files under its own name. Late, its own layer, as Mermaid's is.
RUN curl -fsSL -o /tmp/vega.tgz https://registry.npmjs.org/vega/-/vega-6.4.4.tgz \
 && echo "bbe28283fb69db5380f45d6273570ae1ebfaf4fd6a792213743151697b53d62e  /tmp/vega.tgz" | sha256sum -c - \
 && curl -fsSL -o /tmp/vega-lite.tgz https://registry.npmjs.org/vega-lite/-/vega-lite-6.5.0.tgz \
 && echo "811230a6bfd2cdbfc359d0c38f624a90df86657b7f251b67be88bcc4eee32b7f  /tmp/vega-lite.tgz" | sha256sum -c - \
 && mkdir -p /tmp/vega /tmp/vega-lite /opt/vendor/vega \
 && tar -xzf /tmp/vega.tgz -C /tmp/vega package/build/vega.min.js package/LICENSE \
 && tar -xzf /tmp/vega-lite.tgz -C /tmp/vega-lite package/build/vega-lite.min.js package/LICENSE \
 && cp /tmp/vega/package/build/vega.min.js /opt/vendor/vega/vega.min.js \
 && cp /tmp/vega/package/LICENSE /opt/vendor/vega/LICENSE-vega \
 && cp /tmp/vega-lite/package/build/vega-lite.min.js /opt/vendor/vega/vega-lite.min.js \
 && cp /tmp/vega-lite/package/LICENSE /opt/vendor/vega/LICENSE-vega-lite \
 && rm -rf /tmp/vega /tmp/vega-lite /tmp/vega.tgz /tmp/vega-lite.tgz
# The notices of the code inside the two files, which carry none themselves.
COPY support/figures/NOTICES-vega.txt /opt/vendor/vega/NOTICES-vega.txt

# Cloudflare's own deploy CLI, used by deploy.py for the Pages destination,
# PINNED EXACTLY at the newest 4.x on 2026-10-31 (#699): the exact pin keeps
# the image reproducible and stops an upstream CLI change from breaking
# publishing for a teacher mid-semester. It was held at 4.80.0, below 4.87
# (the first wrangler whose engines need Node 22), until both platforms ran
# Node 22.23.4 - the image since #640, Windows' runtime since #675 - so the
# ceiling is retired on both. 4.156.0 bundles undici 7.30.1 in its own
# wrangler-dist/cli.js (4.80.0 bundled 7.24.4), and npm audit finds no
# advisory in its tree, against 35 in 4.80.0's. Since 4.108 a NEW static
# project deployed by an AI agent goes to Workers instead of Pages; deploy.py
# passes --branch (an argument that delegation refuses) and makes the
# project through the API first, and docker exec hands wrangler six named
# variables only (documentation/07). Its own layer, late, so the next bump
# re-runs this (~222 MB) and nothing above it; contracts/toolchain.json ->
# pins -> wrangler carries why. Moved to 4.171.1 (#1066, published
# 2026-12-07): 4.156.0's miniflare pins ws 8.21.0 exactly, which has a high
# advisory (GHSA-37g9-w4hg-h9qr, fixed in 8.23.0); 4.171.1's pins ws 8.23.1.
# That one has four high advisories of its own (2026-12-30, #667), and every
# wrangler up to 4.177.0, the newest that day, still pins it. So wrangler is
# installed in a project of its own, /opt/wrangler, whose package.json overrides
# ws to exactly 8.23.4: `npm install -g` reads no overrides. It is the shape
# Windows' runtime has always had, and it leaves a lockfile for the npm audit.
# When a wrangler pins ws 8.23.4 or later itself, the override can go.
RUN mkdir -p /opt/wrangler && cd /opt/wrangler \
 && echo '{"name":"plantoir-wrangler","private":true,"overrides":{"ws":"8.23.4"}}' > package.json \
 && npm install --no-audit --save-exact wrangler@4.171.1 \
 && npm ls ws@8.23.4 \
 && ln -s /opt/wrangler/node_modules/.bin/wrangler /usr/bin/wrangler \
 && npm cache clean --force

# Tunes drawn from a page's ```abc fence at BUILD time, and played in the
# student's browser (#679): abcjs 6.7.2 and linkedom 0.18.15 (the document
# abcjs draws into under Node), from the LOCKFILE beside support/music's
# package.json, which pins all 18 packages. 13 MB, 1,129 files. Into its own
# folder, /opt/vendor/music-engine, as the TikZ engine is; a site carries only
# abcjs's one prebuilt file (static/abcjs/abcjs-basic-min.js, 511,968 bytes)
# and only while a page students can see has a tune with Play. The SOUNDS are
# not here: each is downloaded on the teacher's computer the first time a
# tune needs it and kept (keptDownloads, kind `sounds`; 239 MB in all, of
# which a site uses a handful). After wrangler's layer, as late as the other
# npm layers allow, so a change to it rebuilds nothing above (#566 review
# M9's order). MIT and ISC; THIRD_PARTY_LICENSES.md; contracts/toolchain.json
# -> pins abcjs, linkedom carries the why.
COPY support/music/package.json support/music/package-lock.json /opt/vendor/music-engine/
RUN cd /opt/vendor/music-engine \
 && npm ci --omit=dev --no-audit --no-fund \
 && npm ls abcjs@6.7.2 \
 && npm ls linkedom@0.18.15 \
 && npm cache clean --force

# What turns a .tex file into a PDF (#1254, rulings 361 to 366): an assistant's
# handouts and vocabulary sets are typeset HERE, so nothing is installed on a
# teacher's Mac. Never part of a class website. Everything is fetched while
# this image is made; scripts/typeset.py then runs with no network at all.
#   - Poppler, which turns a page of a finished PDF into a picture and counts
#     its pages (Debian's, at or above the version measured);
#   - Pygments, which colours code for LaTeX's minted;
#   - Tectonic, its line-breaking rules and the Noto Sans fonts, each pinned
#     by SHA-256 (scripts/typesetting_files.py);
#   - Tectonic's typesetting files, in a layer of their own: the pages in
#     support/typesetting/warm say which, and their bytes are checked too.
#     Tectonic's server is asked first, then Plantoir's own copy
#     (FILES_COPY_ADDRESSES in typesetting_files.py).
RUN apt-get update && apt-get install -y --no-install-recommends poppler-utils \
 && dpkg --compare-versions "$(dpkg-query -W -f='${Version}' poppler-utils)" ge 25.03.0-5+deb13u4 \
 && apt-get clean && rm -rf /var/lib/apt/lists/* \
 && echo "Pygments==2.21.1 --hash=sha256:25abec17e464ad42ce80606a0f2f9d9097c59868e168ec41f28620c1d74f15e6" > /tmp/pygments.txt \
 && pip install --no-cache-dir --require-hashes -r /tmp/pygments.txt && rm /tmp/pygments.txt
COPY scripts/typesetting_files.py scripts/https_trust.py /tmp/typesetting/
RUN test "$(python3 /tmp/typesetting/typesetting_files.py versions)" = "Tectonic 0.17.0, ICU 71.1, Noto Sans CJK 2.004" \
 && python3 /tmp/typesetting/typesetting_files.py programs /opt/vendor/typesetting
COPY support/typesetting/warm /tmp/typesetting/warm
RUN python3 /tmp/typesetting/typesetting_files.py files /opt/vendor/typesetting /tmp/typesetting/warm \
 && rm -rf /tmp/typesetting

# Copy patched Quartz components into place
COPY patches/Explorer.tsx /opt/quartz/quartz/components/Explorer.tsx
COPY patches/FolderContent.tsx /opt/quartz/quartz/components/pages/FolderContent.tsx
COPY patches/explorer.inline.ts /opt/quartz/quartz/components/scripts/explorer.inline.ts
# Whether a page reaches the built site is decided by `publish:`, not `draft:`
# — the teacher's word, and the polarity they actually use.
COPY patches/publish.ts /opt/quartz/quartz/plugins/filters/publish.ts
COPY patches/filters-index.ts /opt/quartz/quartz/plugins/filters/index.ts
COPY patches/Head.tsx /opt/quartz/quartz/components/Head.tsx
COPY patches/build.ts /opt/quartz/quartz/build.ts

# Copy in setup_course.py, build_site.py, deploy.py
# toolchain_paths.py is the shared path shim: in here its container defaults
# apply untouched; the Windows-native runtime points it elsewhere via
# PLANTOIR_* environment variables.
COPY scripts/toolchain_paths.py /opt/scripts/toolchain_paths.py
COPY scripts/contracts.py /opt/scripts/contracts.py
# How long a machine line may be (#666): site_health, build_site and
# how_i_teach print their list-carrying lines through it.
COPY scripts/machine_line.py /opt/scripts/machine_line.py
# Where every script opens a web address (#1228). In this image it is urllib
# as it always was; on Windows it has Windows check the certificate.
COPY scripts/https_trust.py /opt/scripts/https_trust.py
COPY scripts/site_health.py /opt/scripts/site_health.py
# What a course calls its class pages and which folder they live in. Both
# setup_course.py and build_site.py import it by bare name, which only resolves
# if it is baked in beside them — and setup_course.py is IMPORTED further down
# this file, so a missing copy does not fail at run time, it fails the image
# build. Caught by verify.sh on 2026-09-04, which is the whole reason a
# toolchain change is gated on it: the unit tests were green and the image
# could not be built at all.
COPY scripts/class_pages.py /opt/scripts/class_pages.py
# A course's name, cleaned where it is read (#780): imported by build_site.py,
# setup_course.py and social_card.py by bare name.
COPY scripts/course_names.py /opt/scripts/course_names.py
# The teacher's own domain for one destination of a section (#904): the one
# Python reader of custom_domains, imported by build_site.py by bare name.
COPY scripts/custom_domains.py /opt/scripts/custom_domains.py
# Where a page's CODE is, so a link written inside code is not read as one
# (#313) — imported by build_site.py and setup_course.py; the rule is
# contracts/shared-rules.json → readingALink.whatIsCode.
COPY scripts/markdown_code.py /opt/scripts/markdown_code.py
# One home for "does the built site show this page?" — read by build_site.py
# and setup_course.py, and pinned by contracts/file-formats.json.
COPY scripts/page_visibility.py /opt/scripts/page_visibility.py
# Which pages are still as Plantoir wrote them (#1194): setup_course.py notes
# each page it writes, as contracts/file-formats.json -> pagesAsTheyCame says.
COPY scripts/pages_as_they_came.py /opt/scripts/pages_as_they_came.py
# Pages that print (#454): which pages opt in, a teacher's own PDF, the gate
# that puts the print engine only into sites that use it, and the corners of a
# printed page. Both imported by build_site.py by bare name.
COPY scripts/page_features.py /opt/scripts/page_features.py
# A site's own fonts (#566): build_site.py imports it; the faces are in support/webfonts.
COPY scripts/site_fonts.py /opt/scripts/site_fonts.py
COPY scripts/print_settings.py /opt/scripts/print_settings.py
# A colour scheme's links and folder names can be read (#1195) — imported by
# build_site.py and social_card.py by bare name.
COPY scripts/scheme_colours.py /opt/scripts/scheme_colours.py
# Diagrams and graphs (#485 E1): finds the fences, draws and checks them
# through support/figures/plantoir-figures.mjs, caches, and gates what the site
# carries. Imported by build_site.py by bare name.
COPY scripts/figures.py /opt/scripts/figures.py
# GeoGebra sketches (#578): reads the ```geogebra fences, finds and checks
# each sketch's file, and gates the engine the site carries. Imported by
# build_site.py by bare name.
COPY scripts/geogebra.py /opt/scripts/geogebra.py
# Statistical plots (#1093): reads the ```plot blocks and does their arithmetic.
# Imports geogebra.py and figures.py by bare name.
COPY scripts/plots.py /opt/scripts/plots.py
# And the description of each picture, which plantoir-figures.mjs draws.
COPY scripts/plot_drawing.py /opt/scripts/plot_drawing.py
# And the pass over the pages, with its one guard round each plot, called by
# figures.py.
COPY scripts/plot_pages.py /opt/scripts/plot_pages.py
# And what is said of a plot: why one was not drawn, and its description.
COPY scripts/plot_words.py /opt/scripts/plot_words.py
# PhET simulations (#674), and the folder every file a page downloads the
# first time it uses it is kept in (keptDownloads).
COPY scripts/kept_downloads.py /opt/scripts/kept_downloads.py
COPY scripts/phet.py /opt/scripts/phet.py
# A pasted GeoGebra or PhET frame becomes that block in the build's copy of
# the page (#1207). Imports geogebra.py and phet.py by bare name.
COPY scripts/pasted_frames.py /opt/scripts/pasted_frames.py
# 3D models (#691): turns an embed of a model into its block, reads the ```3d
# blocks, looks into each file and gates the viewer the site carries. Imports
# geogebra.py, figures.py and pasted_frames.py by bare name.
COPY scripts/models.py /opt/scripts/models.py
# Tunes (#679): draws them with support/music/plantoir-music.mjs, keeps their
# sounds beside the simulations (kept_downloads) and stops a build that cannot
# download one, as phet does.
COPY scripts/music.py /opt/scripts/music.py
# Circuits (#487): reads the ```circuit blocks, finds and checks each circuit's
# file, and gates the simulator the site carries. Imports geogebra.py and
# figures.py by bare name.
COPY scripts/circuits.py /opt/scripts/circuits.py
# Runnable Swift (#493): which blocks the launcher must compile (`plan`, run by
# preview.sh through docker exec before the build) and what the build gives
# the site (`prepare`). Imported by build_site.py by bare name.
COPY scripts/swift_blocks.py /opt/scripts/swift_blocks.py
# Windows' half of runnable Swift (#570): getting Swift ready on a PC and the
# compile wrapper. Never run in this image - swift_blocks.py imports them
# only for a Windows toolchain id - but baked because it names them
# (test_baked_modules.py: a module a baked script imports is baked).
COPY scripts/swift_windows_fetch.py /opt/scripts/swift_windows_fetch.py
COPY scripts/swift_windows_compile.py /opt/scripts/swift_windows_compile.py
# Self-check quizzes (#563): the folder check that reads every `> [!quiz]` by
# the site's own rules and writes the words the site's quizzes use. Imported
# by build_site.py by bare name (test_baked_modules.py).
COPY scripts/quizzes.py /opt/scripts/quizzes.py
# My Progress (#545): whether a section gets the page, the page, its Key
# Links entry and the plan the site's emitter reads. Imported by build_site.py
# by bare name (test_baked_modules.py).
COPY scripts/my_progress.py /opt/scripts/my_progress.py
# What the SITE found (#567): a runnable block it showed as plain code, said
# as one folder problem. build_site.py imports it by bare name to write the
# side file, and the site's emitter (plantoirSiteSaid.ts) runs it as a file
# with the build's own Python (test_baked_modules.py).
COPY scripts/site_said.py /opt/scripts/site_said.py
# Which course files a built site carries (#901): build_site.py imports it by
# bare name to check the finished site (a file a page needs is put back, one
# no page names is taken out) and to write the side file the site's emitter
# reads (test_baked_modules.py).
COPY scripts/site_files.py /opt/scripts/site_files.py
# A section's record of its problems (#717): the rows build_site.py writes
# beside the built site, site_said.py adds the site's to and deploy.py a
# refusal to. All three import it by bare name (test_baked_modules.py).
COPY scripts/section_problems.py /opt/scripts/section_problems.py
# The teacher's How I Teach page is never on the website (#209): build_site.py
# asks this at discovery, preflight, the copy lists and a final sweep. Imported
# by bare name, so it must be baked beside it (test_baked_modules.py).
COPY scripts/how_i_teach.py /opt/scripts/how_i_teach.py
# Which processes belong to a section's preview — the one answer, imported by
# build_site.py before a build for publishing so the preview server cannot
# overwrite what was just built. `preview.sh --stop` does NOT run this copy:
# it pipes the recipe's own copy in over stdin, because stop mode must work
# against a container built from an older image and this file would not be in
# one. See contracts/shared-rules.json -> stopPreview.
COPY scripts/stop_preview.py /opt/scripts/stop_preview.py
COPY scripts/setup_course.py /opt/scripts/setup_course.py
COPY scripts/build_site.py /opt/scripts/build_site.py
# Is this course kept for reference, and therefore never deployed? deploy.py
# imports it by bare name, which only resolves if it is baked in beside it —
# and `test_baked_modules.py` fails the image build rather than letting a
# missing copy turn into an ImportError at a teacher's publish.
COPY scripts/reference_course.py /opt/scripts/reference_course.py
COPY scripts/deploy.py /opt/scripts/deploy.py
COPY scripts/social_card.py /opt/scripts/social_card.py
# deploy.py's Netlify ad-badge suppression lives in this sibling module —
# deploy.py imports it by bare name, which only resolves if it is baked in
# beside it.
COPY scripts/netlify_badge.py /opt/scripts/netlify_badge.py
# Live input (#583): which pages a publish isolates, and the _headers block
# that does it - deploy.py imports it by bare name, so it is baked beside it
# (test_baked_modules.py).
COPY scripts/isolation_headers.py /opt/scripts/isolation_headers.py
# Page addresses on Netlify (#628): a Netlify publish lower-cases each page
# link's path in memory as it uploads - deploy.py imports it by bare name, so
# it is baked beside it (test_baked_modules.py).
COPY scripts/netlify_paths.py /opt/scripts/netlify_paths.py
# The site as a folder deploy copies it (#849): every build for deploying
# makes it beside public/ - build_site.py imports it by bare name, so it is
# baked beside it (test_baked_modules.py).
COPY scripts/folder_site.py /opt/scripts/folder_site.py
# GitHub Pages (#669): deploy.py sends a site there, and build_site.py reads
# the address of the section's repository.
COPY scripts/github_pages.py /opt/scripts/github_pages.py
# Sharing a course's unit plans (#709): deploy.sh <CODE> --plans runs
# share_plan.py, which imports unit_plan_site.py (check, stage, the worker,
# names) and deploy.py by bare name, so both are baked beside it.
COPY scripts/unit_plan_site.py /opt/scripts/unit_plan_site.py
COPY scripts/share_plan.py /opt/scripts/share_plan.py
COPY scripts/typeset.py /opt/scripts/typeset.py
COPY scripts/typesetting_files.py /opt/scripts/typesetting_files.py

# Bake the Explorer's hide filter into the image.
#
# The filter — a `filterFn` carrying the CQ4T-OMIT-ANCHOR marker — is what
# makes a teacher's hidden pages actually hidden. `build_site.py` can only
# rewrite the CONTENTS of the `omit` Set inside it; it cannot create the
# filter. And `/opt/quartz` is the scaffold every section's site is copied
# from, so if the filter is not here, it is not in the built site either.
#
# It used to be established only by `setup_course.py` patching the RUNNING
# container at course-creation time. That made it container state rather than
# image state, and any container recreation — which is the documented
# behaviour whenever the recipe hash changes, i.e. after most toolchain
# updates — silently threw it away. The next build then published every page
# the teacher had hidden: Private Notes, Curriculum, Learning Goals. Baking it
# here means a container has it from birth, and setup's identical patch
# becomes a harmless no-op instead of the only source of truth.
#
# Same function, imported rather than copied, so the two cannot drift.
RUN python3 -c "import sys; sys.path.insert(0, '/opt/scripts');     import setup_course; setup_course.ensure_quartz_explorer_anchor()"  && grep -q 'CQ4T-OMIT-ANCHOR' /opt/quartz/quartz.layout.ts

# Copy course metadata lookup & other support files into container
COPY support/ /opt/support/

# The Plantoir contract, read by the scripts themselves (scripts/contracts.py).
# It must be baked in: the container's only bind mount is `courses`, so neither
# the working folder's .toolchain/ nor the app bundle is reachable from in
# here. A contract edit therefore changes the image hash and forces a rebuild —
# accepted deliberately, because the alternative is a shared rule the container
# cannot read.
COPY contracts/ /opt/contracts/

# Bake the side lists' steady labels into the image (#1085 F1), as the hide
# filter above is. Quartz gives each overflow list (Explorer, Table of
# Contents, Backlinks) a random id on every build, so every page changed and
# every publish sent every page. The old fixed id lived only in a RUNNING
# container (setup_course.py patched it there), so a fresh container drew
# random ids again, and three lists on one page shared one label. The same
# function every build runs over the section's copy, imported rather than
# copied; after contracts/ because build_site.py imports its readers.
RUN python3 -c "import sys; sys.path.insert(0, '/opt/scripts'); import build_site; sys.exit(0 if build_site.patch_overflow_list_ids(build_site.toolchain_paths.QUARTZ_DIR / 'quartz' / 'components' / 'OverflowList.tsx') else 1)"  && grep -q 'CQ4T-OVERFLOW-IDS: v1' /opt/quartz/quartz/components/OverflowList.tsx

# Bake the lists of pages' order (#1085 F2, #1086): a curriculum folder's
# list by name, numbers as numbers; every other list newest first, two pages
# with the same date by name, so the bytes are steady. The image lists no
# curriculum folder; every build writes the course's own beside PageList.tsx.
RUN python3 -c "import sys; sys.path.insert(0, '/opt/scripts'); import build_site; sys.exit(0 if build_site.bake_page_list_order(build_site.toolchain_paths.QUARTZ_DIR / 'quartz' / 'components') else 1)"  && grep -q 'CQ4T-PAGE-LIST-ORDER: v1' /opt/quartz/quartz/components/PageList.tsx && grep -q 'CQ4T-PAGE-LIST-ORDER: v1' /opt/quartz/quartz/components/curriculumListFolders.ts

# --- Bake launcher scripts for export ---
RUN mkdir -p /opt/export
COPY setup.sh preview.sh deploy.sh /opt/export/
COPY setup.bat preview.bat deploy.bat /opt/export/
COPY setup.ps1 preview.ps1 deploy.ps1 /opt/export/
# Ensure .sh are executable (no-op on .bat)
RUN chmod +x /opt/export/*.sh || true
# Convert Windows launchers to CRLF line endings
RUN unix2dos /opt/export/*.bat
RUN unix2dos /opt/export/*.ps1

# --- Helper command to export scripts to a mounted folder ---
# Usage (macOS/Linux):   docker run --rm -v "$PWD":/out <image> export-scripts
# Usage (Windows PowerShell): docker run --rm -v "${PWD}:/out" <image> export-scripts
RUN cat >/usr/local/bin/export-scripts <<'EOF'
#!/usr/bin/env bash
set -euo pipefail
DEST="/out"
if [ ! -d "$DEST" ]; then
  echo "❌ No /out mount found. Run with:  -v \"$PWD\":/out"
  exit 1
fi
cp -f /opt/export/* "$DEST"/
chmod +x "$DEST"/*.sh || true
echo "✅ Exported scripts to $DEST:" && ls -1 "$DEST" | sed 's/^/   - /'
EOF
RUN chmod +x /usr/local/bin/export-scripts

# Set default working directory
WORKDIR /teaching

# Default command
CMD ["/bin/bash"]

