<#
Builds the NATIVE Windows toolchain runtime into windows-app/Vendor/runtime/.

This folder is what lets Plantoir build and publish sites with no container,
no WSL2, no Docker and no administrator rights: everything the Dockerfile
used to bake into the Linux image is fetched here as pinned, portable
Windows pieces, and the app ships the folder the same way it ships llama/.

    runtime\node\       Node.js 22.23.4 (win-x64 zip distribution - no
                        installer), and vcruntime140.dll beside node.exe
                        (#965; taken out of Microsoft's own Visual C++
                        Redistributable without running it, #1010; the same
                        file also sits beside the two .node modules in
                        runtime\quartz that import it)
    runtime\python\     Python 3.14.10 embeddable (OpenSSL 3.5.9, #764) +
                        python-frontmatter 1.3.0, PyYAML 6.0.3, Pillow 12.3.0
                        and truststore 0.10.5 (wheels by version AND SHA-256)
    runtime\quartz\     Quartz v4.5.0 + this repo's patches + node_modules
    runtime\wrangler\   wrangler 4.171.1 (npm prefix; Cloudflare deploys)
    runtime\fonts\      Noto Color Emoji (social sharing cards)
    runtime\vendor\     the page features a site carries only when a page
                        asks for them (#496, #503, #568): pagedjs\ (Paged.js
                        0.4.3, and Latin Modern in pagedjs\fonts\),
                        function-plot\ (function-plot 1.25.4), mermaid\
                        (Mermaid 11.4.0, for diagrams, #566), vega\ (Vega
                        6.4.4 and Vega-Lite 6.5.0, which draw statistical
                        plots at build time only, #1093), pyodide\
                        (Pyodide 314.0.7's five runtime files, for runnable
                        Python), tikz-engine\ (node-tikzjax 1.0.5 and its
                        locked dependencies, run at build time only),
                        music-engine\ (abcjs 6.7.2, which draws tunes at
                        build time and plays them in a student's browser, and
                        linkedom 0.18.15, build time only, #679), three\
                        (three.js 0.188.0, adapted by
                        scripts\models_engine.py, for 3D models, #691),
                        geogebra\ (GeoGebra Math Apps 5.4.933.1, adapted by
                        scripts\geogebra_engine.py, for sketches, #578/#687)
                        and circuitjs\ (CircuitJS1 at one commit, built by
                        scripts\circuit_engine.py, for circuits, #487);
                        and, never for a site but for the handouts an outside
                        assistant makes (#1254), typesetting\ (Tectonic
                        0.17.0, its typesetting files and line-breaking rules,
                        and the Noto Sans fonts, all by
                        scripts\typesetting_files.py, with Pygments 2.21.1)
                        and poppler\ (pdfinfo and pdftoppm, which count and
                        show a PDF's pages)
    runtime\manifest.json

Pins mirror the Dockerfile deliberately: Node 22.23.4 because that is the
image's exact pin and Quartz v4.5.0 was revalidated on it (#640, #675);
wrangler 4.171.1 since #1066 (published 2026-12-07; its miniflare pins ws
8.23.1, past the high advisory in 4.156.0's ws 8.21.0; that ws is overridden
to 8.23.4 here, as in the image, #667). Before that it was
4.156.0, the newest 4.x on 2026-10-31, the image's exact pin since #699 and
this runtime's since #719 (it was held at 4.80.0, below 4.87, the first
wrangler whose engines need Node 22, until both platforms ran Node 22.23.4;
that ceiling, mustStayBelow, is retired, and 4.156.0's own undici was 7.30.1
where 4.80.0's was 7.24.4). Python is the one base pin that
does NOT mirror the image (python:3.11-slim, 3.11.15), since #764: 3.11.9 was
the last 3.11 with Windows binaries and its own OpenSSL is 3.0.13 (30 Jan
2024), a line out of support since 2026-09; 3.14.10 is the newest line that
has a supported OpenSSL (3.5 LTS), Windows binaries still coming (3.14 is in
bugfix until about 2027-10) and a win_amd64 wheel for every pin below.
contracts/toolchain.json -> windowsPython holds the version, the OpenSSL
floor and what was rejected. The shared scripts\ must still run on the
image's 3.11 (RuntimePythonTests.TheSharedScriptsParseAsPython311).
Change a pin here and the Dockerfile's reasoning applies to you.

NOT committed (~600 MB of fetched output) - this repository ships recipes,
not binaries. Run once before building the Windows app; re-run after
deleting runtime\ to rebuild it.

RE-RUN IT after pulling a change to any pin below: the run decides from
runtime\manifest.json what is missing, comparing every key's VALUE with its
pin. No manifest: everything is fetched. A BASE pin (node, python, quartz and
the packages moved in its tree, Python's own packages, wrangler, emoji) that differs from the manifest: the run REFUSES and says to
delete runtime\ and re-run, because the base phase cannot be redone in place
(the node folder would be moved INSIDE the old one, and git clone refuses a
non-empty quartz\) - that is a full re-fetch of ~600 MB, as #675's Node 22
bump needs. Until #675 only the base KEYS were checked, never their values,
so a Node bump answered "[OK] Runtime already in place" on Node 20 (measured
2026-10-28 on a copy of a 20.18.1 runtime). Base pins all current but a
VENDOR version, or the TikZ or music engine's lockfile, that differs or is missing (every runtime made before
2026-10-15 lacks them all; before #687, geogebra): runtime\vendor is deleted
and ONLY the vendor phase runs, against the node and python already there,
so nobody fetches ~600 MB again for the vendor pieces.
It never infers a phase from folders: an npm ci that crashed leaves a
node_modules that looks finished. The app's build REFUSES a runtime whose
manifest lacks the vendor keys or names another Node (Plantoir.csproj ->
CheckNativeRuntimeManifest), so a release cannot ship without the engines, or
on the old Node, by accident.
#>
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'

# Node 22.23.4 (#675): the image's exact pin since #640 (nodejs=22.23.4-1nodesource1).
# contracts/toolchain.json -> pins -> node -> windowsRuntimeContains holds this
# line, spacing included, against the contract.
$NodeVersion     = "22.23.4"
# Python 3.14.10 (#764): contracts/toolchain.json -> windowsPython ->
# windowsRuntimeContains is the next line, three spaces and all.
$PythonVersion   = "3.14.10"
# The OpenSSL the runtime's Python must report at least, or the run refuses
# (windowsPython -> opensslAtLeast): a Python bump that went back to a 3.0
# OpenSSL would otherwise be noticed by nobody.
$PythonOpensslAtLeast = "3.5.9"
# What $PythonWheels carries that Python's version does not say (#1228), in the
# manifest so that a runtime fetched before it does not read as current.
# scripts/test_https_trust.py holds this line, the wheel, Plantoir.csproj and
# THIRD_PARTY_LICENSES.md to one another.
$PythonPackages = "truststore 0.10.5"
$WranglerVersion = "4.171.1"
$QuartzTag       = "v4.5.0"
$EmojiFontTag    = "v2.047"
# The packages moved past Quartz's own lockfile (#1066, #1119, #667; js-yaml is
# in the tree twice, Quartz's own 4 and gray-matter's 3), as the npm pkg
# set line below moves them. In the manifest because $QuartzTag does not change
# when only these do, so a runtime fetched before a move read as current.
# scripts/test_npm_audit.py holds this line, the npm line, the Dockerfile and
# Plantoir.csproj to one another.
$QuartzPackages = "ws 8.23.4, js-yaml 4.3.3, cross-spawn 7.1.2, js-yaml 3.15.3, parse5 8.1.1, hast-util-raw 9.2.2"

# The vendor pins (#496, #503). Each URL below is written OUT IN FULL, never
# built from these variables: ToolchainContractTests reads this file as text
# for each pin's `windowsRuntimeContains` in contracts/toolchain.json, the
# same way the Dockerfile is read for `dockerfileContains`. The versions here
# are what the manifest records.
$PagedjsVersion      = "0.4.3"
$LatinModernVersion  = "2.005-1"
$FunctionPlotVersion = "1.25.4"
$MermaidVersion      = "11.4.0"
$VegaVersion         = "6.4.4"
$VegaLiteVersion     = "6.5.0"
$NodeTikzjaxVersion  = "1.0.5"
# The SHA-256 of support\figures\package-lock.json, read with LF line endings
# (Git may check it out with CR LF): the engine's version stays 1.0.5 when only
# a package under it moves (#1119), so the manifest records the lockfile too.
# scripts/test_npm_audit.py holds this line and Plantoir.csproj to the file.
$TikzLockfileSha256 = "2fe7c650d6f323e440d5551933ff94373050151057d2975d507b0cd2dcbb91ea"
$AbcjsVersion        = "6.7.2"
$LinkedomVersion     = "0.18.15"
# The SHA-256 of support\music\package-lock.json, for the same reason (#679).
$MusicLockfileSha256 = "289560919429fff69b641763ecc1ee0fa7e4126d753c87ef37aee19a48ac923c"
$ThreeVersion        = "0.188.0"
$PyodideVersion      = "314.0.7"
# ONE space before the "=", deliberately, not aligned with the lines above:
# contracts/toolchain.json -> pins -> geogebra -> windowsRuntimeContains is
# the next line exactly, with one space, and the test is an ordinal Contains
# (#687).
$GeogebraVersion = "5.4.933.1"
# One space, for the same reason (pins -> circuitjs, #487): the simulator's commit.
$CircuitjsVersion = "602b43ac2c3b17ca7afcd6a2649ead84bec6054f"
# What makes an outside assistant's .tex file into a PDF (#1254). Their
# addresses and hashes are scripts\typesetting_files.py's, which the image runs
# too; it must name these versions or the run refuses. One space, as above.
$TectonicVersion = "0.17.0"
$LineBreakRulesVersion = "71.1"
$TranslationFontsVersion = "2.004"
# The one hash over every typesetting file carried (FILES_SHA256 there): it can
# change while Tectonic's version does not. scripts/test_typesetting_files.py
# holds this line and Plantoir.csproj to it.
$TypesettingFilesSha256 = "05b99d187f8144561e6f0e660aaf52fc5825170c071c0030b5ff18529cfbe16a"
# Pygments, in typesetting\pygments and not with $PythonWheels: nothing but a
# page being typeset uses it, and a base package would mean a full re-fetch.
$PygmentsVersion = "2.21.1"
$PygmentsWheel = "Pygments==2.21.1 --hash=sha256:25abec17e464ad42ce80606a0f2f9d9097c59868e168ec41f28620c1d74f15e6"
# The literal addresses, beside the versions they must carry. A bump that
# edits a version and not its address would compare the manifest against
# the new version while fetching the old bytes (or never fetch at all), so
# the run refuses at once when the two disagree; ToolchainContractTests
# holds each version above against the contract as well (5A review, L2).
$PagedjsUrl      = "https://registry.npmjs.org/pagedjs/-/pagedjs-0.4.3.tgz"
$LatinModernUrl  = "https://deb.debian.org/debian/pool/main/l/lmodern/fonts-lmodern_2.005-1_all.deb"
$LatinModernSnapshotUrl = "https://snapshot.debian.org/archive/debian/20230101T000000Z/pool/main/l/lmodern/fonts-lmodern_2.005-1_all.deb"
$FunctionPlotUrl = "https://registry.npmjs.org/function-plot/-/function-plot-1.25.4.tgz"
$MermaidUrl      = "https://registry.npmjs.org/mermaid/-/mermaid-11.4.0.tgz"
$VegaUrl         = "https://registry.npmjs.org/vega/-/vega-6.4.4.tgz"
$VegaLiteUrl     = "https://registry.npmjs.org/vega-lite/-/vega-lite-6.5.0.tgz"
$NodeTikzjaxSpec = "node-tikzjax@1.0.5"
$AbcjsSpec       = "abcjs@6.7.2"
$LinkedomSpec    = "linkedom@0.18.15"
$ThreeUrl        = "https://registry.npmjs.org/three/-/three-0.188.0.tgz"
$PyodideUrl      = "https://github.com/pyodide/pyodide/releases/download/314.0.7/pyodide-core-314.0.7.tar.bz2"
# GeoGebra's own host first, then the SAME zip attached to a release of
# Plantoir's repository on GitHub (#1231), then plantoir.app's mirror of it
# (pins -> geogebra -> urls, in that order). The address spells the version
# with hyphens, 5-4-933-1.
$GeogebraUrl       = "https://download.geogebra.org/installers/5.4/geogebra-math-apps-bundle-5-4-933-1.zip"
$GeogebraGitHubUrl = "https://github.com/russellgordon/plantoir/releases/download/mirror-geogebra-5.4.933.1/geogebra-math-apps-bundle-5-4-933-1.zip"
$GeogebraMirrorUrl = "https://plantoir.app/mirror/geogebra/geogebra-math-apps-bundle-5-4-933-1.zip"
# The circuit simulator's source (#487): GitHub, then a release of Plantoir's
# repository, then plantoir.app's mirror (pins -> circuitjs -> urls, in that order).
# The last two hold Plantoir's own copy, without the author's icon font (ruling 315.1).
$CircuitjsUrl       = "https://codeload.github.com/pfalstad/circuitjs1/tar.gz/602b43ac2c3b17ca7afcd6a2649ead84bec6054f"
$CircuitjsGitHubUrl = "https://github.com/russellgordon/plantoir/releases/download/mirror-circuitjs-602b43ac2c3b17ca7afcd6a2649ead84bec6054f/circuitjs1-602b43ac2c3b17ca7afcd6a2649ead84bec6054f-no-icon-font.tar.gz"
$CircuitjsMirrorUrl = "https://plantoir.app/mirror/circuitjs/circuitjs1-602b43ac2c3b17ca7afcd6a2649ead84bec6054f-no-icon-font.tar.gz"
foreach ($pair in @(
        @($CircuitjsUrl, "/$CircuitjsVersion"),
        @($CircuitjsGitHubUrl, "mirror-circuitjs-$CircuitjsVersion/circuitjs1-$CircuitjsVersion-no-icon-font.tar.gz"),
        @($CircuitjsMirrorUrl, "circuitjs1-$CircuitjsVersion-no-icon-font.tar.gz"),
        @(($PygmentsWheel -split ' ')[0], "Pygments==$PygmentsVersion"),
        @($PagedjsUrl, "pagedjs-$PagedjsVersion.tgz"),
        @($LatinModernUrl, "fonts-lmodern_${LatinModernVersion}_all.deb"),
        @($LatinModernSnapshotUrl, "fonts-lmodern_${LatinModernVersion}_all.deb"),
        @($FunctionPlotUrl, "function-plot-$FunctionPlotVersion.tgz"),
        @($MermaidUrl, "mermaid-$MermaidVersion.tgz"),
        @($VegaUrl, "vega-$VegaVersion.tgz"),
        @($VegaLiteUrl, "vega-lite-$VegaLiteVersion.tgz"),
        @($NodeTikzjaxSpec, "node-tikzjax@$NodeTikzjaxVersion"),
        @($AbcjsSpec, "abcjs@$AbcjsVersion"),
        @($LinkedomSpec, "linkedom@$LinkedomVersion"),
        @($ThreeUrl, "three-$ThreeVersion.tgz"),
        @($PyodideUrl, "$PyodideVersion/pyodide-core-$PyodideVersion.tar.bz2"),
        @($GeogebraUrl, "geogebra-math-apps-bundle-$($GeogebraVersion.Replace('.', '-')).zip"),
        @($GeogebraMirrorUrl, "geogebra-math-apps-bundle-$($GeogebraVersion.Replace('.', '-')).zip"),
        @($GeogebraGitHubUrl, "mirror-geogebra-$GeogebraVersion/geogebra-math-apps-bundle-$($GeogebraVersion.Replace('.', '-')).zip"))) {
    if (-not $pair[0].EndsWith($pair[1], [StringComparison]::Ordinal)) {
        throw "$($pair[0]) does not carry $($pair[1]): a version above was changed without its address."
    }
}

# SHA-256 of each fixed download (#356, after the mac's #312 pinned its
# helpers). A version pin says WHICH file is asked for; a hash says the file
# that arrived is that one. Measured 2026-10-01 on the build PC (i5-8365U,
# Windows 11 26200): the Node hash equalled nodejs.org's own SHASUMS256.txt for
# v20.18.1, and the v22.23.4 hash below is that file's line for
# node-v22.23.4-win-x64.zip (#675, re-checked 2026-10-23); the Python zip's
# hash is the SHA-256 python.org publishes for python-3.14.10-embed-amd64.zip
# (12,619,664 bytes; checked 2026-11-11, #764 - until then 3.11.9's, whose
# python.exe and python311.dll were byte-identical to the runtime that had
# shipped); the font equals the shipped font. Change a
# version above and its hash must change with it, or the fetch refuses.
# get-pip.py is NOT hashed, deliberately: bootstrap.pypa.io serves one moving
# file with no versioned URL, so a hash would break the build on pip's next
# release while protecting nothing the package pins below do not - those are
# exact versions, fetched by pip from PyPI over TLS.
$NodeZipSha256   = "cbc74b5e0982c9dbb41525fd8fb5dcd32fbee237863f7829072f4639a1ce5f20"
$PythonZipSha256 = "90905e64a840557d8c1bc4f5b74db3d7ee85e3ffb217611cac1c7813acea4159"
$PythonZipLength = 12619664
# The four wheels, by version AND hash (#764; until then by version only,
# from PyPI over TLS). Each is PyPI's own SHA-256 for the cp314 win_amd64
# file (py3-none-any for python-frontmatter and truststore), read from
# https://pypi.org/pypi/<name>/<version>/json and equal to what pip resolved
# with --only-binary on 2026-11-11. The versions are the image's
# (ToolchainContractTests holds each line's `name==version` against pins ->
# pythonFrontmatter, pyyaml, pillow). A Python bump changes the cp tag, and
# with it every binary wheel's hash: pip --require-hashes then refuses, which
# is the point. python-frontmatter's one dependency is PyYAML, so --no-deps
# with all four named is complete.
# truststore (#1228) is Windows' alone: it has Windows check the certificate of
# every https address the scripts open (scripts/https_trust.py), so the image
# has no pin for it. It needs no other package. Its hash was read from PyPI on
# 2026-12-28.
$PythonWheels = @(
    "python-frontmatter==1.3.0 --hash=sha256:9f7dd9260bec99044219159a329f64f039087f9d1a2124c9442556f2fe6f82ec",
    "PyYAML==6.0.3 --hash=sha256:4a2e8cebe2ff6ab7d1050ecd59c25d4c8bd7e6f400f5f82b96557ac0abafd0ac",
    "Pillow==12.3.0 --hash=sha256:fdafc9cce40277e0f7a0feabce0ee50dd2fa1800f3b38015e51296b5e814048d",
    "truststore==0.10.5 --hash=sha256:9aaaedaefaf06d8b206278cf8b5012bc897f485a874503501e12d776df78951c"
)
# The Visual C++ runtime beside node.exe AND beside the two modules that
# import it (#965): contracts/toolchain.json -> windowsNodeVcRuntime.
# lightningcss and the Typst compiler's .node files import VCRUNTIME140.dll,
# which a clean Windows does not have. Node loads a .node file with
# LoadLibraryExW(LOAD_WITH_ALTERED_SEARCH_PATH), so Windows looks for that
# module's libraries first in the MODULE's own folder, then in System32 and
# the Windows folder, and only then on PATH: node.exe's folder is reached
# only because the launchers put it on PATH, and behind any older copy in
# System32. So the copy beside each module is the one found, with or without
# PATH and ahead of System32; the copy beside node.exe (Russell's first
# ruling) stays for anything Node itself, or a PATH search, would want.
# Where the file comes from (#1010, Russell's ruling of 2026-11-19 on #1006):
# Microsoft's own Visual C++ v14 Redistributable for x64, the download
# Microsoft's "Latest supported Visual C++ Redistributable downloads" page
# links, NOT the copy inside Python's embeddable zip (that copy is Python's,
# under Python's licence, and stays beside python.exe). The redistributable
# is never RUN: running it installs the runtime into System32 and needs
# administrator rights, and its /layout option copies only the bundle itself
# (measured 2026-11-19). It is a WiX Burn bundle whose attached container is
# a cabinet ('MSCF') at a fixed offset; that container holds the x64 minimum
# runtime's cabinet (payload a4, packages\vcRuntimeMinimum_amd64\cab1.cab),
# and that cabinet holds vcruntime140.dll under its file key
# vcruntime140.dll_amd64. So: download, check the bundle's SHA-256 and
# size, copy the container out at the pinned offset and length, and take the
# two levels out with Windows' own expand.exe, as swift_windows_fetch.py does
# for the Swift installer. Nothing is installed and no administrator rights
# are needed (measured at Medium integrity, 2026-11-19).
# The download is the versioned address on Microsoft's server that the
# permalink resolved to on 2026-11-19; the permalink
# (https://aka.ms/vc14/vc_redist.x64.exe) always serves the LATEST, so it
# is tried only if the versioned address stops answering, and a newer
# bundle there is refused by the hash below until these lines and the
# contract move with it.
# NativeModuleImportsTests holds these lines, spacing included, to the
# contract (windowsNodeVcRuntime -> files and redistributable).
$NodeVcRuntimeVersion = "14.52.37029.0"
$NodeVcRuntimeSha256  = "eb1ee979bf02324712346e5bdbfc59c785388bc50d18cc2688aae4b0734915a0"
$NodeVcRuntimeLength  = 176488
$VcRedistVersion   = "14.52.37029.0"
$VcRedistUrl       = "https://download.visualstudio.microsoft.com/download/pr/78d061c5-9ef3-42ab-98ed-3309d1095dc4/9C02C9ED120F671B900E6B9471D890E3B2414117A7E53F4AE2E855466FA2B7C9/VC_redist.x64.exe"
$VcRedistPermalink = "https://aka.ms/vc14/vc_redist.x64.exe"
$VcRedistSha256    = "9c02c9ed120f671b900e6b9471d890e3b2414117a7e53f4ae2e855466fa2b7c9"
$VcRedistLength    = 18863624
$VcRedistContainerOffset = 629952
$VcRedistContainerLength = 18223522
$VcRedistPayload         = "a4"
$VcRedistPayloadLength   = 1060683
$VcRedistMember          = "vcruntime140.dll_amd64"
# The module folders, relative to runtime\ (windowsNodeVcRuntime ->
# besideModules). Each must exist and hold a .node file, or the run refuses:
# a Quartz or npm change that moves a module must move this list with it.
# The manifest's nodeVcRuntimeLayout says the copies are in all these places,
# so a runtime that has the node.exe copy only (this branch's first version)
# is repaired in place too.
$NodeVcRuntimeLayout  = "beside-node-and-modules"
$NodeVcRuntimeModuleFolders = @(
    "quartz\node_modules\lightningcss-win32-x64-msvc",
    "quartz\node_modules\@myriaddreamin\typst-ts-node-compiler-win32-x64-msvc"
)
$EmojiFontSha256 = "39ee3c587e10e89669b9ff32703261d10d5f9c4dd5ad147b6b5a1c5200591817"
# The vendor tarballs' hashes are the contract's own (toolchain.json ->
# pins -> sha256, and fileSha256 for the one file kept), checked here as the
# Dockerfile checks them. The Debian package's hash was measured 2026-10-15
# (i5-8365U, Windows 11 Pro 26200) from deb.debian.org; the six fonts inside
# it equal latinModern.files, the SHA-256s verify.sh checks in the image.
$PagedjsTgzSha256      = "a79baaa94d15cf952e6327950fa886ba7533bdce92194b677d9d1b4cce6c17c5"
$PagedMinJsSha256      = "c4af9ac4a80f15e4abf53e11fdf34659dc4913f61b541652811cfa570f397211"
$LatinModernDebSha256  = "027cd4ddc91b9254bd7fd9b9ce55d58c095319f691d4d7cbd09d2e4a99c58398"
$FunctionPlotTgzSha256 = "33974ca53165365f585601f3e304e882107b44aa8a360d0b2b089ab9daf24a77"
$FunctionPlotJsSha256  = "4e3cc6d8015e517b0356178bc6409405db2b31385ac655b657aaad7120b802d1"
$MermaidTgzSha256      = "26f7d5d5498cd889b32f911349b3772d517d99cb7c021f6a9cadca0d19f20e12"
$MermaidJsSha256       = "1bca2e3c09f0e33ccc6e701e9c79d5cfa87d5e929b35d3a4aea4e1ec069dc87b"
$VegaTgzSha256         = "bbe28283fb69db5380f45d6273570ae1ebfaf4fd6a792213743151697b53d62e"
$VegaJsSha256          = "6ab760065de58bd8f906202f791679778a758ba20c76de15fbaf7720e08dea4c"
$VegaLiteTgzSha256     = "811230a6bfd2cdbfc359d0c38f624a90df86657b7f251b67be88bcc4eee32b7f"
$VegaLiteJsSha256      = "83e215e84e308ee8688fa6503ba0f1cf8a3c05c0d61df2841a0b92bf86809e00"
# three.js (#691): scripts\models_engine.py checks the same hash again.
$ThreeTgzSha256        = "6a831e501974e52888e996ef7f02dd6e4d964e469717f3171249a14049d8b8d9"
# The one file of abcjs a site carries (pins -> abcjs -> fileSha256).
$AbcjsJsSha256         = "3290ef44c918d5e882029d3a47ad3dd63c16c8819da5abe921f3d1e642b4f4f0"
$LatinModernFiles = [ordered]@{
    "lmroman10-regular.otf"    = "1aa18cfefa58132c52ce5de70db1fd1154201c19cd2b2cdaffba4906a33e6852"
    "lmroman10-bold.otf"       = "102fe06c430a8b681b2bf6876b7cd967ae4d47b4b6b41d915eb7913b726d9fb1"
    "lmroman10-italic.otf"     = "c1fce25075567bb8dbf2151658c3b442690041db17a2d49fc9e55905ea5b7169"
    "lmroman10-bolditalic.otf" = "c37a28eed7a6e03f792b98b5e5f637b2fcda378bb4855f99284f1a88fe35f124"
    "lmsans10-bold.otf"        = "a597b710326c1a8a2c7238d808e5d38711638a72a32383478db4829d63afd687"
    "lmmono10-regular.otf"     = "22deb6d3be3ffcb40b33f0e010afb256c677d97c2a2bdee1f5740cdc97751558"
}
# Pyodide 314.0.7 (#455, #568): the tarball and the five files kept from it,
# the contract's own hashes (toolchain.json -> pins -> pyodide: sha256 and
# files), checked here as the Dockerfile checks them.
$PyodideTarSha256 = "2abdcc2e35208af406e07724cffa85bc582ced97e9028383ecf5462541393f95"
$PyodideTarLength = 6757104
# GeoGebra Math Apps 5.4.933.1 (#578, #687): the contract's zip hash and size
# (pins -> geogebra -> sha256), checked whichever host answered.
# scripts\geogebra_engine.py checks the same hash again before it adapts.
$GeogebraZipSha256 = "409095947e065bce5bde20b8a6d56a60e2b3cb3cce6947e817a802513515ec0c"
$GeogebraZipLength = 33461640
# The circuit simulator's source (#487; pins -> circuitjs -> sha256, the
# author's own file, and -> copy, Plantoir's copy without his icon font).
$CircuitjsSha256 = "95e78ab10cf8fa1401983dd11cab4bd3038c239627c9eff2573360a369062400"
$CircuitjsLength = 6990270
$CircuitjsCopySha256 = "88e53de4bb4e257c456e10959600e1de4641ab9d6051ac3872630306a92e3ab0"
$CircuitjsCopyLength = 6859156
$PyodideFiles = [ordered]@{
    "pyodide.mjs"       = "6f1d60f7bf529beb300f0f47983c921d3982363640ba20af0e38efdddbc66109"
    "pyodide.asm.mjs"   = "f7cdc8ece80678ceb712f8e65ebe6d3a83203a180c399865f49612a051693635"
    "pyodide.asm.wasm"  = "cc36e3cab04fdfc9a63ff13eb52eae2b911bf46c025cc7b281f394bd3de1d5e6"
    "python_stdlib.zip" = "fa1957e5777068fc4f7437f96d860ae2fbe9c19732ba06c84e004ec16dd7dd7a"
    "pyodide-lock.json" = "5dc2fc119108bc148c7457dc86e7675b5c87e1cafd420b9c34c1eaef7b36c010"
}
$NodeTikzjaxTexFiles = [ordered]@{
    "tex\core.dump.gz"     = "ae9f69dfe3837606240c5b9cb50f86aa0ee7463bbae4c26f2843b17eb155b91f"
    "tex\tex.wasm.gz"      = "f8667f45e90039832df4f62550f10ff0c2f47781dbfdde9510f0ff3f360a61ba"
    "tex\tex_files.tar.gz" = "492271c589ab2d7b64c22a09f927ea09cd5ee3fc696a46067ddea2da4693c86f"
}

# Poppler for Windows (#1254, ruling 366). NOT PINNED YET: no version, address
# or hash had been measured when this was written, and a hash is never guessed.
# Fill all five together from what a PC measures, and give the contract's
# popplerUtils pin the same. $PopplerUrls is asked in order, and plantoir.app's
# copy is last (#1273). $PopplerSource is where the source of this very
# version is offered, as its licence asks.
$PopplerVersion = ""
$PopplerUrls = @()
$PopplerZipSha256 = ""
$PopplerZipLength = 0
$PopplerSource = ""

$VendorDir  = $PSScriptRoot
$RepoRoot   = (Resolve-Path (Join-Path $VendorDir "..\..")).Path
$Runtime    = Join-Path $VendorDir "runtime"
$Manifest   = Join-Path $Runtime "manifest.json"
# The checked vcruntime140.dll, kept between runs so a repair in place needs
# no second download of Microsoft's 18 MB bundle (#1010). OUTSIDE runtime\,
# which the installer packs whole; not committed (.gitignore). A file there
# whose SHA-256 is not the pin is deleted and fetched again, never used.
$VcRuntimeCache = Join-Path $VendorDir "vc-runtime"
$VendorOut  = Join-Path $Runtime "vendor"
# Set before ANY phase: the vendor phase alone, against an existing runtime,
# runs this node and this python (the plan review's M4).
$nodeDir    = Join-Path $Runtime "node"
$pyDir      = Join-Path $Runtime "python"
# Windows' own bsdtar by full path: Git's GNU tar may come first on PATH, and
# it reads "C:" in a path as a remote host.
$Tar        = Join-Path $env:SystemRoot "System32\tar.exe"

$BaseKeys   = @("node", "python", "quartz", "wrangler", "emoji")
$VendorPins = [ordered]@{
    pagedjs      = $PagedjsVersion
    latinModern  = $LatinModernVersion
    functionPlot = $FunctionPlotVersion
    mermaid      = $MermaidVersion
    vega         = $VegaVersion
    vegaLite     = $VegaLiteVersion
    nodeTikzjax  = $NodeTikzjaxVersion
    tikzLockfile = $TikzLockfileSha256
    abcjs        = $AbcjsVersion
    linkedom     = $LinkedomVersion
    musicLockfile = $MusicLockfileSha256
    three        = $ThreeVersion
    pyodide      = $PyodideVersion
    geogebra     = $GeogebraVersion
    circuitjs    = $CircuitjsVersion
    tectonic     = $TectonicVersion
    typesettingFiles = $TypesettingFilesSha256
    lineBreakRules = $LineBreakRulesVersion
    translationFonts = $TranslationFontsVersion
    pygments     = $PygmentsVersion
    poppler      = $PopplerVersion
}
$BasePins   = [ordered]@{
    node     = $NodeVersion
    python   = $PythonVersion
    pythonPackages = $PythonPackages
    quartz   = $QuartzTag
    quartzPackages = $QuartzPackages
    wrangler = $WranglerVersion
    emoji    = $EmojiFontTag
}

# Each lockfile this clone holds must be the one its pin above names, or the
# manifest would record one tree and npm ci install another.
$tikzLockfileText = [IO.File]::ReadAllText((Join-Path $RepoRoot "support\figures\package-lock.json")).Replace("`r`n", "`n")
$sha256 = [Security.Cryptography.SHA256]::Create()
$tikzLockfileFound = -join ($sha256.ComputeHash([Text.Encoding]::UTF8.GetBytes($tikzLockfileText)) | ForEach-Object { $_.ToString("x2") })
$sha256.Dispose()
if ($tikzLockfileFound -ne $TikzLockfileSha256) {
    throw "support\figures\package-lock.json has SHA-256 $tikzLockfileFound (with LF line endings), and the pin here is ${TikzLockfileSha256}: change them together."
}
$musicLockfileText = [IO.File]::ReadAllText((Join-Path $RepoRoot "support\music\package-lock.json")).Replace("`r`n", "`n")
$sha256 = [Security.Cryptography.SHA256]::Create()
$musicLockfileFound = -join ($sha256.ComputeHash([Text.Encoding]::UTF8.GetBytes($musicLockfileText)) | ForEach-Object { $_.ToString("x2") })
$sha256.Dispose()
if ($musicLockfileFound -ne $MusicLockfileSha256) {
    throw "support\music\package-lock.json has SHA-256 $musicLockfileFound (with LF line endings), and the pin here is ${MusicLockfileSha256}: change them together."
}

# What to run is decided from the manifest's keys AND VALUES, never from
# folders. A base value that differs from its pin refuses (see the header:
# the base phase cannot be redone in place); before #675 only the keys were
# checked, and a Node bump was answered "already in place".
$runBase = $true
$vcRuntimeOnly = $false
$existing = $null
if (Test-Path $Manifest) {
    $existing = Get-Content $Manifest -Raw | ConvertFrom-Json
    $names = @($existing.PSObject.Properties.Name)
    foreach ($key in $BaseKeys) {
        if ($names -notcontains $key) {
            throw "runtime\manifest.json has no '$key': this is not a runtime this script made. Delete $Runtime and re-run."
        }
    }
    foreach ($key in $BasePins.Keys) {
        if ([string]$existing.$key -ne $BasePins[$key]) {
            $found = if ($names -contains $key) { [string]$existing.$key } else { "(not recorded)" }
            throw ("runtime\manifest.json says $key $found, and the pin is now $($BasePins[$key]). " +
                   "That part of the runtime cannot be replaced in place: delete $Runtime and re-run (a full fetch, about 600 MB).")
        }
    }
    $vendorCurrent = $true
    foreach ($key in $VendorPins.Keys) {
        if ($names -notcontains $key -or [string]$existing.$key -ne $VendorPins[$key]) { $vendorCurrent = $false }
    }
    # nodeVcRuntime (#965) is repaired IN PLACE: one file, from the cache or
    # from Microsoft's redistributable (#1010), copied to its places.
    $vcRuntimeCurrent = ($names -contains "nodeVcRuntime") -and ([string]$existing.nodeVcRuntime -eq $NodeVcRuntimeVersion) -and
                        ($names -contains "nodeVcRuntimeLayout") -and ([string]$existing.nodeVcRuntimeLayout -eq $NodeVcRuntimeLayout)
    if ($vendorCurrent -and $vcRuntimeCurrent) {
        Write-Host "[OK] Runtime already in place ($Runtime)." -ForegroundColor Green
        Write-Host "     Delete that folder and re-run to fetch it again."
        exit 0
    }
    $runBase = $false
    if ($vendorCurrent) {
        Write-Host "The runtime predates the Visual C++ runtime beside node.exe and its modules (#965): placing it only." -ForegroundColor Cyan
        $vcRuntimeOnly = $true
    }
    else {
        Write-Host "The runtime predates the current page-feature pins: fetching runtime\vendor only." -ForegroundColor Cyan
    }
}

# Before anything is deleted or downloaded.
if (-not $vcRuntimeOnly -and (-not $PopplerVersion -or $PopplerUrls.Count -eq 0 -or -not $PopplerZipSha256 -or
                              -not $PopplerZipLength -or -not $PopplerSource)) {
    throw "Poppler for Windows is not pinned yet (#1254): fill the five `$Poppler lines in this script first. Nothing was changed."
}

$Temp = Join-Path ([IO.Path]::GetTempPath()) ("plantoir-runtime-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Force $Temp | Out-Null

function Assert-Sha256([string]$Path, [string]$Sha256, [long]$Length = -1) {
    $got = (Get-FileHash -Algorithm SHA256 -LiteralPath $Path).Hash.ToLowerInvariant()
    if ($got -ne $Sha256.ToLowerInvariant()) { throw "$Path : its SHA-256 is $got, the pin is $Sha256" }
    $size = (Get-Item -LiteralPath $Path).Length
    if ($Length -ge 0 -and $size -ne $Length) { throw "$Path : $size bytes, the pin says $Length" }
}

# Written the way it always was (Set-Content -Encoding utf8, which under
# Windows PowerShell 5.1 starts with a BOM; ConvertFrom-Json takes it).
function Write-RuntimeManifest($Fields) {
    $Fields.made = (Get-Date).ToString("yyyy-MM-dd HH:mm:ss")
    [pscustomobject]$Fields | ConvertTo-Json | Set-Content $Manifest -Encoding utf8
}

# The manifest as it should read while runtime\vendor is absent or being
# made: every key found (or the base keys on a fresh run) WITHOUT the
# vendor keys. Written BEFORE the vendor folder is touched, so a run
# that dies part-way leaves a manifest the app's build refuses
# (CheckNativeRuntimeManifest) and the next run repairs by the vendor-only
# path, rather than one naming engines that are not there (5A review, L1
# and L3).
function Get-BaseFields {
    $fields = [ordered]@{}
    if ($existing) {
        foreach ($p in $existing.PSObject.Properties) {
            if ($VendorPins.Contains($p.Name) -or $p.Name -eq "made") { continue }
            $fields[$p.Name] = $p.Value
        }
    }
    else {
        $fields.node     = $NodeVersion
        $fields.python   = $PythonVersion
        $fields.pythonPackages = $PythonPackages
        $fields.quartz   = $QuartzTag
        $fields.quartzPackages = $QuartzPackages
        $fields.wrangler = $WranglerVersion
        $fields.emoji    = $EmojiFontTag
    }
    # Every caller runs Install-NodeVcRuntime BEFORE it writes these fields,
    # so the manifest never names a copy that is not there (#965).
    $fields.nodeVcRuntime = $NodeVcRuntimeVersion
    $fields.nodeVcRuntimeLayout = $NodeVcRuntimeLayout
    return $fields
}

# #965: vcruntime140.dll from $From (the cache Get-MicrosoftVcRuntime filled
# from Microsoft's redistributable, #1010) to beside node.exe and beside each module in
# $NodeVcRuntimeModuleFolders, every copy checked by its own SHA-256 and size
# before and after. A module's own folder is where Windows looks first for
# the libraries of a .node file Node loads (see the pin lines above), so
# every Node however started finds it, launcher or not, and ahead of an
# older copy in System32. $RuntimeFolder is the runtime the module folders
# are under (passed, not read from the script's $Runtime, so the function
# can be lifted between its markers and run on a made-up runtime).
# BEGIN Install-NodeVcRuntime
function Install-NodeVcRuntime([string]$From, [string]$To, [string]$RuntimeFolder) {
    $source = Join-Path $From "vcruntime140.dll"
    if (-not (Test-Path -LiteralPath $source)) {
        throw "$From has no vcruntime140.dll to place beside node.exe and its modules (#965, #1010)."
    }
    Assert-Sha256 $source $NodeVcRuntimeSha256 $NodeVcRuntimeLength
    $places = @($To)
    foreach ($relative in $NodeVcRuntimeModuleFolders) {
        $folder = Join-Path $RuntimeFolder $relative
        if (-not (Get-ChildItem -LiteralPath $folder -Filter "*.node" -File -ErrorAction SilentlyContinue)) {
            throw "$folder holds no .node file (#965): the module that imports vcruntime140.dll has moved, so contracts/toolchain.json -> windowsNodeVcRuntime -> besideModules and `$NodeVcRuntimeModuleFolders here must move with it."
        }
        $places += $folder
    }
    foreach ($place in $places) {
        $target = Join-Path $place "vcruntime140.dll"
        Copy-Item -LiteralPath $source -Destination $target -Force
        Assert-Sha256 $target $NodeVcRuntimeSha256 $NodeVcRuntimeLength
        Write-Host "vcruntime140.dll $NodeVcRuntimeVersion in $place." -ForegroundColor Green
    }
}
# END Install-NodeVcRuntime

# $CurlOptions: how hard to try. The default is what every download here has
# always had; GeoGebra passes the Dockerfile's own flags (see its section).
function Fetch([string]$Url, [string]$To, [string]$Sha256 = "", [string[]]$CurlOptions = @("--retry", "3")) {
    Write-Host "Fetching $Url" -ForegroundColor Cyan
    & curl.exe -fL @CurlOptions -o $To $Url
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path $To)) { throw "Failed to download $Url" }
    if ($Sha256) {
        $got = (Get-FileHash -Algorithm SHA256 -LiteralPath $To).Hash.ToLowerInvariant()
        if ($got -ne $Sha256.ToLowerInvariant()) {
            Remove-Item -LiteralPath $To -Force -ErrorAction SilentlyContinue
            throw "Refused $Url : its SHA-256 is $got, the pin is $Sha256"
        }
    }
}

# #1010: copy the cabinet attached to Microsoft's redistributable out of it,
# exactly as pinned: 'MSCF' at $Offset, the cabinet's own length field
# (cbCabinet) equal to $Length, and the whole of it inside the file.
function Copy-AttachedCabinet([string]$From, [string]$To, [long]$Offset, [long]$Length) {
    $source = [IO.File]::OpenRead($From)
    try {
        $header = New-Object byte[] 12
        $source.Position = $Offset
        $read = $source.Read($header, 0, 12)
        if ($read -ne 12 -or [Text.Encoding]::ASCII.GetString($header, 0, 4) -ne "MSCF") {
            throw "$From has no cabinet at offset $Offset (#1010): the pinned redistributable has changed shape."
        }
        $cabinetBytes = [BitConverter]::ToUInt32($header, 8)
        if ($cabinetBytes -ne $Length -or ($Offset + $Length) -gt $source.Length) {
            throw "$From : the cabinet at $Offset is $cabinetBytes bytes, the pin says $Length (#1010)."
        }
        $source.Position = $Offset
        $target = [IO.File]::Create($To)
        try {
            $buffer = New-Object byte[] 1048576
            $left = $Length
            while ($left -gt 0) {
                $want = [int][Math]::Min([long]$buffer.Length, $left)
                $got = $source.Read($buffer, 0, $want)
                if ($got -le 0) { throw "$From ends inside its cabinet (#1010)." }
                $target.Write($buffer, 0, $got)
                $left -= $got
            }
        }
        finally { $target.Dispose() }
    }
    finally { $source.Dispose() }
}

# #1010: one named file out of a cabinet, with Windows' own expand.exe (by
# full path, as tar.exe is), into $Folder. Returns the file's path.
function Expand-CabinetFile([string]$Cabinet, [string]$Name, [string]$Folder) {
    New-Item -ItemType Directory -Force $Folder | Out-Null
    $expand = Join-Path $env:SystemRoot "System32\expand.exe"
    # stdout only: under $ErrorActionPreference = 'Stop', Windows PowerShell
    # 5.1 turns a native tool's redirected stderr into a terminating error.
    $said = & $expand $Cabinet "-F:$Name" $Folder
    $found = Join-Path $Folder $Name
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $found)) {
        throw "expand.exe could not take $Name out of $Cabinet (#1010): $($said | Out-String)"
    }
    return $found
}

# #1010: the folder holding Microsoft's vcruntime140.dll, checked by SHA-256
# and size. From the cache when it holds the pinned file; otherwise from
# Microsoft's Visual C++ Redistributable (see the pin lines above for why it
# is taken apart rather than run), and the cache is filled. $Work is a
# temporary folder the caller removes.
function Get-MicrosoftVcRuntime([string]$Cache, [string]$Work) {
    $cached = Join-Path $Cache "vcruntime140.dll"
    if (Test-Path -LiteralPath $cached) {
        $cachedSha = (Get-FileHash -Algorithm SHA256 -LiteralPath $cached).Hash.ToLowerInvariant()
        $cachedLength = (Get-Item -LiteralPath $cached).Length
        if ($cachedSha -eq $NodeVcRuntimeSha256 -and $cachedLength -eq $NodeVcRuntimeLength) {
            Write-Host "vcruntime140.dll $NodeVcRuntimeVersion from the cache ($Cache)." -ForegroundColor Green
            return $Cache
        }
        Write-Host "The cached vcruntime140.dll is not the pinned file: fetching Microsoft's again." -ForegroundColor Cyan
        Remove-Item -LiteralPath $cached -Force
    }
    $bundle = Join-Path $Work "VC_redist.x64.exe"
    try {
        Fetch $VcRedistUrl $bundle $VcRedistSha256
    }
    catch {
        Write-Host "The pinned address did not give the pinned bundle ($($_.Exception.Message)); trying Microsoft's permalink." -ForegroundColor Cyan
        try {
            Fetch $VcRedistPermalink $bundle $VcRedistSha256
        }
        catch {
            throw ("Microsoft's Visual C++ Redistributable $VcRedistVersion could not be fetched from either address (#1010): $($_.Exception.Message). " +
                   "If the permalink now serves a newer redistributable, contracts/toolchain.json -> windowsNodeVcRuntime and the `$VcRedist* and `$NodeVcRuntime* lines here must move with it.")
        }
    }
    Assert-Sha256 $bundle $VcRedistSha256 $VcRedistLength
    $container = Join-Path $Work "vc-redist-container.cab"
    Copy-AttachedCabinet $bundle $container $VcRedistContainerOffset $VcRedistContainerLength
    $payload = Expand-CabinetFile $container $VcRedistPayload (Join-Path $Work "vc-redist-payload")
    $payloadLength = (Get-Item -LiteralPath $payload).Length
    if ($payloadLength -ne $VcRedistPayloadLength) {
        throw "$payload : $payloadLength bytes, the pin says $VcRedistPayloadLength (#1010)."
    }
    $member = Expand-CabinetFile $payload $VcRedistMember (Join-Path $Work "vc-redist-runtime")
    Assert-Sha256 $member $NodeVcRuntimeSha256 $NodeVcRuntimeLength
    # Written under another name, checked, then renamed (the review of
    # 867ef7859): a run killed mid-copy never leaves a partial file under
    # the cache's own name.
    New-Item -ItemType Directory -Force $Cache | Out-Null
    $partial = Join-Path $Cache "vcruntime140.dll.partial"
    Copy-Item -LiteralPath $member -Destination $partial -Force
    Assert-Sha256 $partial $NodeVcRuntimeSha256 $NodeVcRuntimeLength
    Move-Item -LiteralPath $partial -Destination $cached -Force
    Assert-Sha256 $cached $NodeVcRuntimeSha256 $NodeVcRuntimeLength
    Write-Host "vcruntime140.dll $NodeVcRuntimeVersion taken from Microsoft's Visual C++ Redistributable $VcRedistVersion." -ForegroundColor Green
    return $Cache
}

# Microsoft's vcruntime140.dll is obtained and checked HERE, before anything
# is made in runtime\ (the review of 867ef7859). On a fresh fetch a refused
# bundle (the versioned address gone and the permalink serving a newer one)
# then stops the run with runtime\ untouched, instead of after the ~600 MB
# base phase, where it left a runtime with no manifest that a re-run cannot
# repair in place (see the header: node would be moved inside the old node
# folder, and git clone refuses a non-empty quartz\). Placing it is
# unchanged: Install-NodeVcRuntime, below, in both paths.
try {
    $vcRuntimeSource = Get-MicrosoftVcRuntime $VcRuntimeCache $Temp
}
catch {
    Remove-Item $Temp -Recurse -Force -ErrorAction SilentlyContinue
    throw
}
New-Item -ItemType Directory -Force $Runtime | Out-Null

# The place-the-file-only path (#965), in a try/finally of its own like the
# main run's below, so a refusal part-way still removes $Temp (#1006).
if ($vcRuntimeOnly) {
    try {
        Install-NodeVcRuntime $vcRuntimeSource $nodeDir $Runtime
        $fields = Get-BaseFields
        foreach ($key in $VendorPins.Keys) { $fields[$key] = $VendorPins[$key] }
        Write-RuntimeManifest $fields
        Write-Host ""
        Write-Host "[OK] Native runtime ready at $Runtime" -ForegroundColor Green
    }
    finally {
        Remove-Item $Temp -Recurse -Force -ErrorAction SilentlyContinue
    }
    exit 0
}

# NATIVE-ONLY: bind the preview server and its live-reload websocket to
# loopback (see the call site in the Quartz phase for why). BOTH sites, each
# found exactly once, or the run refuses naming the one that was not (#730,
# the mac's #684): the guard this replaced passed when the file held
# "127.0.0.1" anywhere, so a Quartz bump that respelled the websocket line
# would have put live reload back on every interface, and the firewall dialog
# would have been the only sign. Exactly once rather than at least once: a
# second bind site in a new Quartz is a change somebody must look at, not one
# to rewrite blind. Read and written as UTF-8 with no BOM, byte for byte
# outside the two sites: until #730 Get-Content -Raw read the file as ANSI
# and Set-Content wrote it back with a BOM, which turned the "Get started"
# lines' bullets (handlers.js:217-219) into mojibake in every runtime.
# Lifted between these markers and run by FetchRuntimeLoopbackGuardTests.
# BEGIN Set-QuartzLoopbackBinds
function Set-QuartzLoopbackBinds([string]$Path) {
    $utf8 = New-Object System.Text.UTF8Encoding($false)
    $text = [IO.File]::ReadAllText($Path, $utf8)
    foreach ($site in @(
            @('the preview server', 'server.listen(argv.port)', 'server.listen(argv.port, "127.0.0.1")'),
            @('the live-reload websocket', 'new WebSocketServer({ port: argv.wsPort })', 'new WebSocketServer({ host: "127.0.0.1", port: argv.wsPort })'))) {
        $found = [regex]::Matches($text, [regex]::Escape($site[1])).Count
        if ($found -ne 1) {
            throw "The loopback patch could not rewrite $($site[0]) in quartz/cli/handlers.js: it found $found of '$($site[1])', not exactly 1. Quartz's bind line has changed; look at it before binding it."
        }
        $text = $text.Replace($site[1], $site[2])
        if ([regex]::Matches($text, [regex]::Escape($site[2])).Count -ne 1) {
            throw "The loopback patch rewrote $($site[0]) in quartz/cli/handlers.js but does not find '$($site[2])' exactly once afterwards."
        }
    }
    [IO.File]::WriteAllText($Path, $text, $utf8)
}
# END Set-QuartzLoopbackBinds

# The runtime's Python must carry an OpenSSL at least $AtLeast (#764): it is
# the TLS under every Netlify publish and deploy.py's Cloudflare calls, and
# 3.11.9 shipped 3.0.13 for two years with nothing saying so. Returns the
# OPENSSL_VERSION line it read. Compared as [version] on the number in that
# line ("OpenSSL 3.5.9 29 Sep 2026" -> 3.5.9), NOT on OPENSSL_VERSION_INFO's
# first three fields: for OpenSSL 3 that tuple is (major, minor, 0, patch,
# status) - 3.5.9 is (3, 5, 0, 9, 0) - so its first three read 3.5.0, which
# refused 3.5.9 on this script's first run (2026-11-11). Lifted between these
# markers and run by RuntimePythonTests.TheFetchRefusesAPythonBelowTheOpensslFloor
# against stand-in pythons
# and against the real runtime.
# BEGIN Assert-PythonOpenssl
function Assert-PythonOpenssl([string]$Python, [string]$AtLeast) {
    $said = @(& $Python -I -c "import re, ssl; m = re.match(r'OpenSSL (\d+\.\d+\.\d+)', ssl.OPENSSL_VERSION); print(m.group(1) if m else '0.0.0'); print(ssl.OPENSSL_VERSION)")
    if ($LASTEXITCODE -ne 0 -or $said.Count -lt 2) { throw "$Python could not say which OpenSSL it carries." }
    if ([version]$said[0] -lt [version]$AtLeast) {
        throw "$Python carries $($said[1]), and the runtime needs OpenSSL $AtLeast or newer (contracts/toolchain.json -> windowsPython -> opensslAtLeast)."
    }
    return $said[1]
}
# END Assert-PythonOpenssl

try {
  $env:PATH = "$nodeDir;$env:PATH"
  if ($runBase) {
    # ---- Node.js (portable zip - the whole point is that nothing installs) ----
    $nodeZip = Join-Path $Temp "node.zip"
    Fetch "https://nodejs.org/dist/v$NodeVersion/node-v$NodeVersion-win-x64.zip" $nodeZip $NodeZipSha256
    Expand-Archive $nodeZip -DestinationPath $Temp -Force
    Move-Item (Join-Path $Temp "node-v$NodeVersion-win-x64") $nodeDir
    Write-Host "Node $(& "$nodeDir\node.exe" --version) in place." -ForegroundColor Green

    # ---- Python (embeddable package + pip bootstrap) -------------------------
    $pyZip = Join-Path $Temp "python.zip"
    Fetch "https://www.python.org/ftp/python/$PythonVersion/python-$PythonVersion-embed-amd64.zip" $pyZip $PythonZipSha256
    Assert-Sha256 $pyZip $PythonZipSha256 $PythonZipLength
    Expand-Archive $pyZip -DestinationPath $pyDir -Force
    # The embeddable package ships with `import site` disabled; pip and
    # site-packages need it on.
    $pth = Get-ChildItem $pyDir -Filter "python3*._pth" | Select-Object -First 1
    (Get-Content $pth.FullName) -replace '^#import site$', 'import site' | Set-Content $pth.FullName -Encoding ascii
    $getPip = Join-Path $Temp "get-pip.py"
    Fetch "https://bootstrap.pypa.io/get-pip.py" $getPip
    & "$pyDir\python.exe" $getPip --no-warn-script-location | Out-Null
    # PINNED, and the PyYAML one is not decoration. python-frontmatter parses
    # with PyYAML, which is YAML 1.1 -- and that is the only reason
    # `publish: no` and `publish: off` HIDE a page. PyYAML 7 is expected to
    # move to YAML 1.2, where `no` is the string "no" and every page hidden
    # that way would be republished, silently, in courses already in front of
    # students. `contracts/file-formats.json` -> `pageVisibility` states the
    # 1.1 table as fact and both apps are written against it, so an unpinned
    # upgrade here would fail nothing anywhere. PyYAML is named explicitly
    # rather than left to python-frontmatter's own dependency range, because
    # that range is not ours to control. The versions are the ones the image
    # and this snapshot already carry, so the pins change nothing about what
    # is installed and everything about what can change underneath it.
    # `ToolchainContractTests` holds these against contracts/toolchain.json.
    # Binary wheels only, each checked against $PythonWheels' hash (#764): a
    # missing wheel for this Python refuses rather than building from source.
    $pyReq = Join-Path $Temp "python-wheels.txt"
    $PythonWheels | Set-Content $pyReq -Encoding ascii
    & "$pyDir\python.exe" -m pip install --no-warn-script-location `
        --only-binary :all: --require-hashes --no-deps -r $pyReq | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "pip refused or failed to install the pinned wheels ($pyReq)" }
    & "$pyDir\python.exe" -c "import frontmatter, PIL, truststore; print('frontmatter + Pillow + truststore OK')"
    if ($LASTEXITCODE -ne 0) { throw "Python package verification failed" }
    $pyOpenssl = Assert-PythonOpenssl "$pyDir\python.exe" $PythonOpensslAtLeast
    Write-Host "Python $PythonVersion embeddable in place ($pyOpenssl)." -ForegroundColor Green

    # ---- Quartz, patched exactly as the Dockerfile patches it ----------------
    $quartzDir = Join-Path $Runtime "quartz"
    git clone --quiet --depth 1 --branch $QuartzTag https://github.com/jackyzha0/quartz.git $quartzDir
    if ($LASTEXITCODE -ne 0) { throw "git clone of Quartz $QuartzTag failed" }
    $patches = Join-Path $RepoRoot "patches"
    Copy-Item "$patches\Explorer.tsx"        "$quartzDir\quartz\components\Explorer.tsx" -Force
    Copy-Item "$patches\FolderContent.tsx"   "$quartzDir\quartz\components\pages\FolderContent.tsx" -Force
    Copy-Item "$patches\explorer.inline.ts"  "$quartzDir\quartz\components\scripts\explorer.inline.ts" -Force
    Copy-Item "$patches\publish.ts"          "$quartzDir\quartz\plugins\filters\publish.ts" -Force
    Copy-Item "$patches\filters-index.ts"    "$quartzDir\quartz\plugins\filters\index.ts" -Force
    Copy-Item "$patches\Head.tsx"            "$quartzDir\quartz\components\Head.tsx" -Force
    Copy-Item "$patches\build.ts"            "$quartzDir\quartz\build.ts" -Force
    # The clone is a scaffold, not a repository; keeping .git would ship it.
    Remove-Item (Join-Path $quartzDir ".git") -Recurse -Force

    # NATIVE-ONLY: bind the preview server and its live-reload websocket to
    # loopback. Quartz listens on every interface, and Windows shows a
    # firewall consent dialog naming "Node.js JavaScript Runtime" for any
    # non-loopback listener - machinery in a teacher's face on their very
    # first preview. A preview is only ever browsed at localhost. This must
    # NOT be made a shared patch: inside the container, loopback binding
    # would break Docker's port forwarding, which connects to the
    # container's own address. Set-QuartzLoopbackBinds (above) requires both
    # sites (#730).
    Set-QuartzLoopbackBinds (Join-Path $quartzDir "quartz\cli\handlers.js")

    Write-Host "Installing Quartz dependencies (a few minutes)..." -ForegroundColor Cyan
    Push-Location $quartzDir
    # #1066, the Dockerfile's own move: ws to exactly 8.23.4 and cross-spawn
    # to exactly 7.1.2 (an override), past the versions v4.5.0's lockfile
    # names, which carry high and critical npm advisories. #1119 adds parse5,
    # to exactly 8.1.1 (an override), for the same reason, and with it
    # hast-util-raw, to exactly 9.2.2 (an override): the version Quartz's
    # lockfile names stops the build, or drops words, on a page with HTML in
    # it once parse5 is 8. The two move together. #667 adds js-yaml, twice:
    # Quartz's own to exactly 4.3.3, and gray-matter's to exactly 3.15.3 (an
    # override). $QuartzPackages, above, says the same and goes in the manifest.
    & "$nodeDir\npm.cmd" pkg set dependencies.ws=8.23.4 dependencies.js-yaml=4.3.3 overrides.cross-spawn=7.1.2 overrides.gray-matter.js-yaml=3.15.3 overrides.parse5=8.1.1 overrides.hast-util-raw=9.2.2
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm pkg set for Quartz failed" }
    & "$nodeDir\npm.cmd" install --no-audit --no-fund --silent
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm install for Quartz failed" }
    # The Dockerfile's own guard (#1066 review): one npm ls per package, since
    # one npm ls naming both succeeds when EITHER matches.
    & "$nodeDir\npm.cmd" ls ws@8.23.4 | Out-Null
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm ls ws@8.23.4 failed: Quartz's install did not resolve the pinned ws" }
    & "$nodeDir\npm.cmd" ls js-yaml@4.3.3 | Out-Null
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm ls js-yaml@4.3.3 failed: Quartz's install did not resolve the pinned js-yaml" }
    & "$nodeDir\npm.cmd" ls js-yaml@3.15.3 | Out-Null
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm ls js-yaml@3.15.3 failed: Quartz's install did not resolve gray-matter's overridden js-yaml" }
    & "$nodeDir\npm.cmd" ls cross-spawn@7.1.2 | Out-Null
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm ls cross-spawn@7.1.2 failed: Quartz's install did not resolve the overridden cross-spawn" }
    & "$nodeDir\npm.cmd" ls parse5@8.1.1 | Out-Null
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm ls parse5@8.1.1 failed: Quartz's install did not resolve the overridden parse5" }
    & "$nodeDir\npm.cmd" ls hast-util-raw@9.2.2 | Out-Null
    if ($LASTEXITCODE -ne 0) { Pop-Location; throw "npm ls hast-util-raw@9.2.2 failed: Quartz's install did not resolve the overridden hast-util-raw" }
    Pop-Location

    # Bake the Explorer hide-filter anchor AND the side lists' steady labels
    # (#1085 F1: each overflow list's id from a counter, overflow-1,
    # overflow-2, ..., where the old fixed "j8p48f" made three lists on a
    # page share one), same functions the Dockerfile, setup wizard and every
    # build run, imported rather than copied so they cannot drift. Baking BOTH here matters: the
    # runtime is shared by every working folder, so the wizard's own pass
    # over these files must always find them already patched and write
    # nothing - a wizard writing into the shared bundle races concurrent
    # builds and fails outright on an unwritable install.
    $env:PLANTOIR_QUARTZ_DIR = $quartzDir
    $env:PLANTOIR_SUPPORT_DIR = Join-Path $RepoRoot "support"
    $env:PLANTOIR_CONTRACTS_DIR = Join-Path $RepoRoot "contracts"
    # -X utf8: setup_course prints a check mark, and with this script's output
    # sent to a file or a pipe Python writes it in the ANSI code page and
    # dies with UnicodeEncodeError ('charmap' cannot encode U+2705) - measured
    # 2026-10-28, the first full re-fetch run with its output to a log (#675).
    & "$pyDir\python.exe" -X utf8 -c "import sys; sys.path.insert(0, r'$RepoRoot\scripts'); import setup_course; setup_course.ensure_quartz_explorer_anchor(); import build_site; sys.exit(0 if build_site.patch_overflow_list_ids(build_site.toolchain_paths.QUARTZ_DIR / 'quartz' / 'components' / 'OverflowList.tsx') and build_site.bake_page_list_order(build_site.toolchain_paths.QUARTZ_DIR / 'quartz' / 'components') else 1)"
    if ($LASTEXITCODE -ne 0) { throw "Baking the Quartz scaffold patches failed" }
    if (-not (Select-String -Path "$quartzDir\quartz\components\OverflowList.tsx" -SimpleMatch -CaseSensitive -Pattern 'CQ4T-OVERFLOW-IDS: v1' -Quiet)) {
        throw "OverflowList.tsx is missing the CQ4T-OVERFLOW-IDS: v1 marker - every page would change on every build"
    }
    if (-not (Select-String -Path "$quartzDir\quartz\components\PageList.tsx" -SimpleMatch -CaseSensitive -Pattern 'CQ4T-PAGE-LIST-ORDER: v1' -Quiet)) {
        throw "PageList.tsx is missing the CQ4T-PAGE-LIST-ORDER: v1 marker - the Curriculum list would go by date and same-date pages would shuffle"
    }
    if (-not (Test-Path -LiteralPath "$quartzDir\quartz\components\curriculumListFolders.ts")) {
        throw "curriculumListFolders.ts is missing - Quartz could not build PageList.tsx"
    }
    if (-not (Select-String -Path "$quartzDir\quartz.layout.ts" -Pattern 'CQ4T-OMIT-ANCHOR' -Quiet)) {
        throw "quartz.layout.ts is missing the CQ4T-OMIT-ANCHOR marker - hidden pages would publish"
    }
    # And the sidebar's hide rule must be v2 from birth (#272 / mac #265):
    # a top-level item by its stored name, not a page's title at any depth.
    # build_site.ensure_sidebar_hide_rule_current repairs an old one on every
    # build, but the bundle should never need it. -SimpleMatch and
    # -CaseSensitive: the marker is a literal, and Select-String ignores case
    # by default.
    if (-not (Select-String -Path "$quartzDir\quartz.layout.ts" -SimpleMatch -CaseSensitive -Pattern 'CQ4T-HIDE-RULE: v2' -Quiet)) {
        throw "quartz.layout.ts is missing the CQ4T-HIDE-RULE: v2 marker - the sidebar's hide switches would not match the site"
    }
    Remove-Item Env:\PLANTOIR_QUARTZ_DIR
    Remove-Item Env:\PLANTOIR_SUPPORT_DIR
    Remove-Item Env:\PLANTOIR_CONTRACTS_DIR
    Write-Host "Quartz $QuartzTag patched and provisioned." -ForegroundColor Green

    # ---- wrangler (Cloudflare's deploy CLI, $WranglerVersion, #699/#719/#1066) --
    $wranglerDir = Join-Path $Runtime "wrangler"
    New-Item -ItemType Directory -Force $wranglerDir | Out-Null
    # The Dockerfile's own override (#667): this wrangler's miniflare pins ws
    # 8.23.1, which has high advisories. $QuartzPackages moved in the same
    # change, so the manifest already refuses a runtime fetched before it.
    [IO.File]::WriteAllText((Join-Path $wranglerDir "package.json"), '{"name":"plantoir-wrangler","private":true,"overrides":{"ws":"8.23.4"}}')
    & "$nodeDir\npm.cmd" install --prefix $wranglerDir --no-audit --no-fund --silent --save-exact "wrangler@$WranglerVersion"
    if ($LASTEXITCODE -ne 0) { throw "npm install of wrangler failed" }
    & "$nodeDir\npm.cmd" ls --prefix $wranglerDir ws@8.23.4 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "npm ls ws@8.23.4 failed: wrangler's install did not resolve the overridden ws" }
    if (-not (Test-Path "$wranglerDir\node_modules\.bin\wrangler.cmd")) { throw "wrangler.cmd not found after install" }
    Write-Host "wrangler $WranglerVersion in place." -ForegroundColor Green

    # ---- Colour emoji font for the social sharing cards ----------------------
    $fontsDir = Join-Path $Runtime "fonts"
    New-Item -ItemType Directory -Force $fontsDir | Out-Null
    Fetch "https://github.com/googlefonts/noto-emoji/raw/$EmojiFontTag/fonts/NotoColorEmoji.ttf" (Join-Path $fontsDir "NotoColorEmoji.ttf") $EmojiFontSha256
  }

    # ---- runtime\vendor: the page features (#496, #503) ----------------------
    # The native mirror of the Dockerfile's /opt/vendor. build_site.py finds
    # it with no new variable: toolchain_paths.VENDOR_DIR is
    # PLANTOIR_QUARTZ_DIR's parent + "vendor", and the launchers set
    # PLANTOIR_QUARTZ_DIR to runtime\quartz. Always made from nothing: a
    # half-made vendor folder from a crashed run is never trusted.
    #
    # The manifest loses its vendor keys FIRST (on a fresh run this is the
    # first manifest written, right after the base phases): from here until
    # the end, a failure leaves a runtime the build refuses and a re-run
    # finishes by fetching runtime\vendor alone.
    Install-NodeVcRuntime $vcRuntimeSource $nodeDir $Runtime
    Write-RuntimeManifest (Get-BaseFields)
    if (Test-Path $VendorOut) { Remove-Item $VendorOut -Recurse -Force }
    New-Item -ItemType Directory -Force $VendorOut | Out-Null
    $vendorClock = [Diagnostics.Stopwatch]::StartNew()

    # Paged.js 0.4.3 (#454): the print layout. paged.min.js and its licence.
    $pagedjsDir = Join-Path $VendorOut "pagedjs"
    New-Item -ItemType Directory -Force $pagedjsDir | Out-Null
    $pagedjsTgz = Join-Path $Temp "pagedjs.tgz"
    Fetch $PagedjsUrl $pagedjsTgz $PagedjsTgzSha256
    $pagedjsTmp = Join-Path $Temp "pagedjs"
    New-Item -ItemType Directory -Force $pagedjsTmp | Out-Null
    & $Tar -xzf $pagedjsTgz -C $pagedjsTmp package/dist/paged.min.js package/LICENSE.md
    if ($LASTEXITCODE -ne 0) { throw "Unpacking Paged.js failed" }
    Copy-Item (Join-Path $pagedjsTmp "package\dist\paged.min.js") $pagedjsDir
    Copy-Item (Join-Path $pagedjsTmp "package\LICENSE.md") $pagedjsDir
    Assert-Sha256 (Join-Path $pagedjsDir "paged.min.js") $PagedMinJsSha256 502617
    Write-Host "Paged.js $PagedjsVersion in place." -ForegroundColor Green

    # Latin Modern (#499): the six faces a printed handout is set in, beside
    # Paged.js so the same gate carries them. From Debian's own
    # fonts-lmodern_2.005-1_all.deb, the package the image's apt installs, so
    # the bytes are the image's; snapshot.debian.org keeps it if the pool
    # moves on. The .deb is an ar archive, which Windows' bsdtar reads; its
    # data.tar.xz is unpacked with the runtime's Python (tarfile + lzma)
    # rather than bsdtar, because whether a given Windows' bsdtar was built
    # with xz is not something to assume (this PC's 3.8.9 was; older Windows
    # 10 builds are not known to be). UNMODIFIED: the GUST Font License asks
    # that a changed font be renamed. Debian's copyright file carries it.
    $fontsOut = Join-Path $pagedjsDir "fonts"
    New-Item -ItemType Directory -Force $fontsOut | Out-Null
    $lmDeb = Join-Path $Temp "fonts-lmodern.deb"
    try {
        Fetch $LatinModernUrl $lmDeb $LatinModernDebSha256
    }
    catch {
        Write-Host "deb.debian.org did not serve it ($($_.Exception.Message)); trying snapshot.debian.org" -ForegroundColor Yellow
        Fetch $LatinModernSnapshotUrl $lmDeb $LatinModernDebSha256
    }
    $lmTmp = Join-Path $Temp "lmodern"
    New-Item -ItemType Directory -Force $lmTmp | Out-Null
    & $Tar -xf $lmDeb -C $lmTmp data.tar.xz
    if ($LASTEXITCODE -ne 0) { throw "Reading the fonts-lmodern package failed" }
    $lmScript = Join-Path $Temp "unpack_lmodern.py"
    @'
import os, shutil, sys, tarfile
data, out, names = sys.argv[1], sys.argv[2], sys.argv[3:]
wanted = {"./usr/share/texmf/fonts/opentype/public/lm/" + n: n for n in names}
wanted["./usr/share/doc/fonts-lmodern/copyright"] = "LICENSE-Latin-Modern.txt"
found = set()
with tarfile.open(data, "r:xz") as archive:
    for member in archive:
        target = wanted.get(member.name)
        if target is None or not member.isfile():
            continue
        with archive.extractfile(member) as source, open(os.path.join(out, target), "wb") as sink:
            shutil.copyfileobj(source, sink)
        found.add(member.name)
missing = sorted(set(wanted) - found)
if missing:
    sys.exit("not in the package: " + ", ".join(missing))
'@ | Set-Content $lmScript -Encoding ascii
    & "$pyDir\python.exe" -I $lmScript (Join-Path $lmTmp "data.tar.xz") $fontsOut @($LatinModernFiles.Keys)
    if ($LASTEXITCODE -ne 0) { throw "Unpacking Latin Modern failed" }
    foreach ($name in $LatinModernFiles.Keys) { Assert-Sha256 (Join-Path $fontsOut $name) $LatinModernFiles[$name] }
    Write-Host "Latin Modern $LatinModernVersion in place." -ForegroundColor Green

    # function-plot 1.25.4 (#503): the graphs. The folder name is load-bearing
    # (figures.GRAPH_ENGINE, page_features.GATED_ASSETS): it is copied into a
    # site's static\ under the same name.
    $fpDir = Join-Path $VendorOut "function-plot"
    New-Item -ItemType Directory -Force $fpDir | Out-Null
    $fpTgz = Join-Path $Temp "function-plot.tgz"
    Fetch $FunctionPlotUrl $fpTgz $FunctionPlotTgzSha256
    $fpTmp = Join-Path $Temp "function-plot"
    New-Item -ItemType Directory -Force $fpTmp | Out-Null
    & $Tar -xzf $fpTgz -C $fpTmp package/dist/function-plot.js package/LICENSE
    if ($LASTEXITCODE -ne 0) { throw "Unpacking function-plot failed" }
    Copy-Item (Join-Path $fpTmp "package\dist\function-plot.js") $fpDir
    Copy-Item (Join-Path $fpTmp "package\LICENSE") $fpDir
    Assert-Sha256 (Join-Path $fpDir "function-plot.js") $FunctionPlotJsSha256 202953
    Write-Host "function-plot $FunctionPlotVersion in place." -ForegroundColor Green

    # Mermaid 11.4.0 (#566): the diagrams. The package's one-file build and its
    # licence, as the Dockerfile takes them. The folder name is load-bearing
    # (page_features.GATED_ASSETS): it is copied into a site's static\ under
    # the same name.
    $mermaidDir = Join-Path $VendorOut "mermaid"
    New-Item -ItemType Directory -Force $mermaidDir | Out-Null
    $mermaidTgz = Join-Path $Temp "mermaid.tgz"
    Fetch $MermaidUrl $mermaidTgz $MermaidTgzSha256
    $mermaidTmp = Join-Path $Temp "mermaid"
    New-Item -ItemType Directory -Force $mermaidTmp | Out-Null
    & $Tar -xzf $mermaidTgz -C $mermaidTmp package/dist/mermaid.min.js package/LICENSE
    if ($LASTEXITCODE -ne 0) { throw "Unpacking Mermaid failed" }
    Copy-Item (Join-Path $mermaidTmp "package\dist\mermaid.min.js") $mermaidDir
    Copy-Item (Join-Path $mermaidTmp "package\LICENSE") $mermaidDir
    Assert-Sha256 (Join-Path $mermaidDir "mermaid.min.js") $MermaidJsSha256 2571838
    Write-Host "Mermaid $MermaidVersion in place." -ForegroundColor Green

    # Vega 6.4.4 and Vega-Lite 6.5.0 (#1093): what draws statistical plots while
    # a site is made. One file of each and its licence, as the Dockerfile takes
    # them, in one folder; never copied into a site. Then one small plot is
    # drawn with the runtime's own node, which checks both files against
    # contracts\toolchain.json as it loads them.
    $vegaDir = Join-Path $VendorOut "vega"
    New-Item -ItemType Directory -Force $vegaDir | Out-Null
    $vegaTgz = Join-Path $Temp "vega.tgz"
    Fetch $VegaUrl $vegaTgz $VegaTgzSha256
    $vegaTmp = Join-Path $Temp "vega"
    New-Item -ItemType Directory -Force $vegaTmp | Out-Null
    & $Tar -xzf $vegaTgz -C $vegaTmp package/build/vega.min.js package/LICENSE
    if ($LASTEXITCODE -ne 0) { throw "Unpacking Vega failed" }
    Copy-Item (Join-Path $vegaTmp "package\build\vega.min.js") $vegaDir
    Copy-Item (Join-Path $vegaTmp "package\LICENSE") (Join-Path $vegaDir "LICENSE-vega")
    Assert-Sha256 (Join-Path $vegaDir "vega.min.js") $VegaJsSha256 528249
    $vegaLiteTgz = Join-Path $Temp "vega-lite.tgz"
    Fetch $VegaLiteUrl $vegaLiteTgz $VegaLiteTgzSha256
    $vegaLiteTmp = Join-Path $Temp "vega-lite"
    New-Item -ItemType Directory -Force $vegaLiteTmp | Out-Null
    & $Tar -xzf $vegaLiteTgz -C $vegaLiteTmp package/build/vega-lite.min.js package/LICENSE
    if ($LASTEXITCODE -ne 0) { throw "Unpacking Vega-Lite failed" }
    Copy-Item (Join-Path $vegaLiteTmp "package\build\vega-lite.min.js") $vegaDir
    Copy-Item (Join-Path $vegaLiteTmp "package\LICENSE") (Join-Path $vegaDir "LICENSE-vega-lite")
    Assert-Sha256 (Join-Path $vegaDir "vega-lite.min.js") $VegaLiteJsSha256 257954
    # The notices of the code inside the two files, which carry none themselves.
    Copy-Item (Join-Path $RepoRoot "support\figures\NOTICES-vega.txt") $vegaDir
    & "$nodeDir\node.exe" (Join-Path $RepoRoot "support\figures\plot-engine-smoke.mjs") --engine $vegaDir --toolchain (Join-Path $RepoRoot "contracts\toolchain.json")
    if ($LASTEXITCODE -ne 0) { throw "Vega and Vega-Lite did not draw with the runtime's node (the line above says why)" }
    Write-Host "Vega $VegaVersion and Vega-Lite $VegaLiteVersion in place." -ForegroundColor Green

    # Pyodide 314.0.7 (#455, #568): runs a page's ```python run blocks in the
    # student's browser. Five files of the core tarball are kept - pyodide.mjs
    # (the module a module worker imports), pyodide.asm.mjs, pyodide.asm.wasm,
    # python_stdlib.zip and pyodide-lock.json - with a README naming the
    # licence, MPL-2.0 (the tarball carries no LICENSE file). The folder name
    # is load-bearing (page_features.RUNNER_LANGUAGES -> engine): it is copied
    # into a site's static\ under the same name, with
    # support\gated\pyodide\plantoir-worker.js laid over it.
    # Unpacked with the runtime's own Python (tarfile + bz2), as the Dockerfile
    # does with python3 -m tarfile, rather than bsdtar. MEASURED 2026-10-22:
    # this PC's bsdtar (3.8.9, bz2lib 1.0.8) does read bzip2 - but, as with
    # Latin Modern's xz above, an older Windows 10 bsdtar is not known to, and
    # the embeddable Python's _bz2 is certainly there.
    $pyoDir = Join-Path $VendorOut "pyodide"
    New-Item -ItemType Directory -Force $pyoDir | Out-Null
    $pyoTar = Join-Path $Temp "pyodide-core.tar.bz2"
    Fetch $PyodideUrl $pyoTar $PyodideTarSha256
    Assert-Sha256 $pyoTar $PyodideTarSha256 $PyodideTarLength
    $pyoScript = Join-Path $Temp "unpack_pyodide.py"
    @'
import os, shutil, sys, tarfile
archive_path, out, names = sys.argv[1], sys.argv[2], sys.argv[3:]
wanted = {"pyodide/" + n: n for n in names}
found = set()
with tarfile.open(archive_path, "r:bz2") as archive:
    for member in archive:
        target = wanted.get(member.name)
        if target is None or not member.isfile():
            continue
        with archive.extractfile(member) as source, open(os.path.join(out, target), "wb") as sink:
            shutil.copyfileobj(source, sink)
        found.add(member.name)
missing = sorted(set(wanted) - found)
if missing:
    sys.exit("not in the tarball: " + ", ".join(missing))
'@ | Set-Content $pyoScript -Encoding ascii
    & "$pyDir\python.exe" -I $pyoScript $pyoTar $pyoDir @($PyodideFiles.Keys)
    if ($LASTEXITCODE -ne 0) { throw "Unpacking Pyodide failed" }
    foreach ($name in $PyodideFiles.Keys) { Assert-Sha256 (Join-Path $pyoDir $name) $PyodideFiles[$name] }
    # The Dockerfile's README line, byte for byte (ASCII, one LF).
    [IO.File]::WriteAllText((Join-Path $pyoDir "README.txt"),
        "Pyodide $PyodideVersion (MPL-2.0). Source: https://github.com/pyodide/pyodide/tree/$PyodideVersion`n",
        (New-Object Text.UTF8Encoding $false))
    $pyoBytes = (Get-ChildItem $pyoDir -File | Where-Object Name -ne "README.txt" | Measure-Object -Property Length -Sum).Sum
    Write-Host ("Pyodide $PyodideVersion in place: {0:N0} bytes in five files." -f $pyoBytes) -ForegroundColor Green

    # node-tikzjax 1.0.5 (#503): the TikZ engine, run at BUILD time by
    # support\figures\plantoir-figures.mjs with the runtime's node. Installed
    # from the LOCKFILE, which pins all 136 packages under it - never
    # `npm install`. NOT named `tikz`: that is a site's fonts folder, and this
    # one is never copied into a site.
    $tikzDir = Join-Path $VendorOut "tikz-engine"
    New-Item -ItemType Directory -Force $tikzDir | Out-Null
    Copy-Item (Join-Path $RepoRoot "support\figures\package.json") $tikzDir
    Copy-Item (Join-Path $RepoRoot "support\figures\package-lock.json") $tikzDir
    Write-Host "Installing the TikZ engine from its lockfile..." -ForegroundColor Cyan
    Push-Location $tikzDir
    try {
        & "$nodeDir\npm.cmd" ci --omit=dev --no-audit --no-fund --silent
        if ($LASTEXITCODE -ne 0) { throw "npm ci of the TikZ engine failed" }
        & "$nodeDir\npm.cmd" ls $NodeTikzjaxSpec | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "npm ls $NodeTikzjaxSpec failed: the lockfile did not install the pinned engine" }
        $installed = @(& "$nodeDir\npm.cmd" ls --all --parseable --omit=dev)
    }
    finally { Pop-Location }
    $tikzjax = Join-Path $tikzDir "node_modules\node-tikzjax"
    foreach ($name in $NodeTikzjaxTexFiles.Keys) { Assert-Sha256 (Join-Path $tikzjax $name) $NodeTikzjaxTexFiles[$name] }
    $engineFiles = @(Get-ChildItem $tikzDir -Recurse -File -Force)
    $engineBytes = ($engineFiles | Measure-Object -Property Length -Sum).Sum
    # npm ls --parseable lists the folder itself first, then each package.
    Write-Host ("TikZ engine node-tikzjax $NodeTikzjaxVersion in place: {0} packages, {1} files, {2:N1} MB." -f `
        ($installed.Count - 1), $engineFiles.Count, ($engineBytes / 1MB)) -ForegroundColor Green

    # abcjs 6.7.2 and linkedom 0.18.15 (#679): tunes from a page's ```abc
    # fences, drawn at BUILD time by support\music\plantoir-music.mjs with the
    # runtime's node, from support\music's LOCKFILE, as the TikZ engine is. The
    # folder's name is load-bearing (scripts\music.py -> ENGINE_FOLDER). A site
    # carries only abcjs's one prebuilt file, so that file's own hash is checked
    # here, as the Dockerfile checks it. The SOUNDS are not here: each is
    # downloaded, against its pin, the first time a tune needs it.
    $musicDir = Join-Path $VendorOut "music-engine"
    New-Item -ItemType Directory -Force $musicDir | Out-Null
    Copy-Item (Join-Path $RepoRoot "support\music\package.json") $musicDir
    Copy-Item (Join-Path $RepoRoot "support\music\package-lock.json") $musicDir
    Write-Host "Installing the music engine from its lockfile..." -ForegroundColor Cyan
    Push-Location $musicDir
    try {
        & "$nodeDir\npm.cmd" ci --omit=dev --no-audit --no-fund --silent
        if ($LASTEXITCODE -ne 0) { throw "npm ci of the music engine failed" }
        foreach ($spec in @($AbcjsSpec, $LinkedomSpec)) {
            & "$nodeDir\npm.cmd" ls $spec | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "npm ls $spec failed: the lockfile did not install the pinned music engine" }
        }
        $musicInstalled = @(& "$nodeDir\npm.cmd" ls --all --parseable --omit=dev)
    }
    finally { Pop-Location }
    Assert-Sha256 (Join-Path $musicDir "node_modules\abcjs\dist\abcjs-basic-min.js") $AbcjsJsSha256
    $musicFiles = @(Get-ChildItem $musicDir -Recurse -File -Force)
    $musicBytes = ($musicFiles | Measure-Object -Property Length -Sum).Sum
    Write-Host ("Music engine abcjs $AbcjsVersion and linkedom $LinkedomVersion in place: {0} packages, {1} files, {2:N1} MB." -f `
        ($musicInstalled.Count - 1), $musicFiles.Count, ($musicBytes / 1MB)) -ForegroundColor Green

    # three.js 0.188.0 (#691): what lets a student turn a page's 3D models,
    # copied into a site's static\three only while a page students can see has
    # one. The folder name is load-bearing (page_features.GATED_ASSETS).
    # scripts\models_engine.py `adapt` is the ONE recipe, the same file the
    # Dockerfile runs, so both platforms carry identical bytes (the pin's
    # `files` hashes); never re-implemented here.
    $threeRecipe = Join-Path $RepoRoot "scripts\models_engine.py"
    $threeSays = (& "$pyDir\python.exe" -I $threeRecipe version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $threeSays -ne $ThreeVersion) {
        throw "scripts\models_engine.py prepares three.js '$threeSays', and the pin here is ${ThreeVersion}: change them together."
    }
    $threeTgz = Join-Path $Temp "three.tgz"
    Fetch $ThreeUrl $threeTgz $ThreeTgzSha256
    & "$pyDir\python.exe" -I $threeRecipe adapt $threeTgz (Join-Path $VendorOut "three")
    if ($LASTEXITCODE -ne 0) { throw "Preparing three.js failed (scripts\models_engine.py adapt)" }
    Write-Host "three.js $ThreeVersion in place." -ForegroundColor Green

    # GeoGebra Math Apps 5.4.933.1 (#578, #687): the engine a page's
    # ```geogebra sketches run on, copied into a site's static\geogebra only
    # while a page students can see has a sketch (page_features). The folder
    # name is load-bearing (toolchain_paths.VENDOR_DIR \ geogebra).
    # scripts\geogebra_engine.py `adapt` is the ONE recipe, the same file the
    # Dockerfile runs: it checks the zip's hash, keeps 117 files and makes six
    # exact replacements, so both platforms carry identical bytes (the pin's
    # `files` hashes say so in ToolchainContractTests). Never re-implemented
    # here. Its `version` must name the pin first, as the Dockerfile tests.
    # download.geogebra.org timed out on 4 of 8 connections (2026-10-23,
    # Ontario) and keeps no old versions: the Dockerfile's curl flags, then
    # the same zip on a GitHub release (#1231), then plantoir.app's mirror of
    # it (last, #1273), one SHA-256 whichever answered (Fetch refuses, and
    # removes, any other file, so the next address is tried).
    $ggbRecipe = Join-Path $RepoRoot "scripts\geogebra_engine.py"
    $ggbSays = (& "$pyDir\python.exe" -I $ggbRecipe version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $ggbSays -ne $GeogebraVersion) {
        throw "scripts\geogebra_engine.py prepares GeoGebra '$ggbSays', and the pin here is ${GeogebraVersion}: change them together."
    }
    $ggbCurl = @("--retry", "6", "--retry-all-errors", "--retry-delay", "5", "--connect-timeout", "30",
                 "--speed-limit", "1024", "--speed-time", "60")
    $ggbZip = Join-Path $Temp "geogebra-math-apps-bundle.zip"
    $ggbClock = [Diagnostics.Stopwatch]::StartNew()
    $ggbFetched = $false
    foreach ($ggbAddress in @($GeogebraUrl, $GeogebraGitHubUrl, $GeogebraMirrorUrl)) {
        try {
            Fetch $ggbAddress $ggbZip $GeogebraZipSha256 $ggbCurl
            $ggbFetched = $true
            break
        }
        catch {
            Write-Host "$ggbAddress did not give GeoGebra's pinned file ($($_.Exception.Message))" -ForegroundColor Yellow
            Remove-Item -LiteralPath $ggbZip -Force -ErrorAction SilentlyContinue
        }
    }
    if (-not $ggbFetched) { throw "None of GeoGebra's three addresses gave its pinned file." }
    Assert-Sha256 $ggbZip $GeogebraZipSha256 $GeogebraZipLength
    Write-Host ("GeoGebra downloaded in {0:N0} s." -f $ggbClock.Elapsed.TotalSeconds)
    & "$pyDir\python.exe" -I $ggbRecipe adapt $ggbZip (Join-Path $VendorOut "geogebra")
    if ($LASTEXITCODE -ne 0) { throw "Preparing GeoGebra's engine failed (scripts\geogebra_engine.py adapt)" }

    # CircuitJS1 (#487): the simulator a page's ```circuit blocks run on, copied
    # into a site's static\circuitjs only while a page students can see has a
    # circuit. scripts\circuit_engine.py `adapt` is the ONE recipe, the same
    # file the Dockerfile runs: it checks the source's hash, makes its changes,
    # and builds with the esbuild in Quartz's own node_modules.
    $circuitRecipe = Join-Path $RepoRoot "scripts\circuit_engine.py"
    $circuitSays = (& "$pyDir\python.exe" -I $circuitRecipe version | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $circuitSays -ne $CircuitjsVersion) {
        throw "scripts\circuit_engine.py prepares the circuit simulator '$circuitSays', and the pin here is ${CircuitjsVersion}: change them together."
    }
    $circuitTar = Join-Path $Temp "circuitjs1.tar.gz"
    $circuitFetched = $false
    foreach ($circuitSource in @(
            @($CircuitjsUrl, $CircuitjsSha256, $CircuitjsLength),
            @($CircuitjsGitHubUrl, $CircuitjsCopySha256, $CircuitjsCopyLength),
            @($CircuitjsMirrorUrl, $CircuitjsCopySha256, $CircuitjsCopyLength))) {
        $circuitAddress, $circuitSha256, $circuitLength = $circuitSource
        try {
            Fetch $circuitAddress $circuitTar $circuitSha256 $ggbCurl
            Assert-Sha256 $circuitTar $circuitSha256 $circuitLength
            $circuitFetched = $true
            break
        }
        catch {
            Write-Host "$circuitAddress did not give the circuit simulator's pinned source ($($_.Exception.Message))" -ForegroundColor Yellow
            Remove-Item -LiteralPath $circuitTar -Force -ErrorAction SilentlyContinue
        }
    }
    if (-not $circuitFetched) { throw "None of the circuit simulator's three addresses gave its pinned source." }
    # The recipe runs `node`: this runtime's own, for this one command.
    $pathBefore = $env:PATH
    try {
        $env:PATH = "$nodeDir;$pathBefore"
        & "$pyDir\python.exe" -I $circuitRecipe adapt $circuitTar (Join-Path $VendorOut "circuitjs") `
            (Join-Path $RepoRoot "support\circuits") (Join-Path $Runtime "quartz\node_modules")
        if ($LASTEXITCODE -ne 0) { throw "Preparing the circuit simulator failed (scripts\circuit_engine.py adapt)" }
    }
    finally { $env:PATH = $pathBefore }

    # Typesetting (#1254): what scripts\typeset.py runs for an outside
    # assistant's handout. scripts\typesetting_files.py is the ONE recipe, the
    # same file the Dockerfile runs: every download is pinned there, Tectonic's
    # own server is asked for the typesetting files before Plantoir's copy on
    # GitHub, and one hash judges them whichever answered. Pygments goes in
    # first: `files` typesets a page that has coloured code.
    $typesetRecipe = Join-Path $RepoRoot "scripts\typesetting_files.py"
    $typesetPins = "Tectonic $TectonicVersion, ICU $LineBreakRulesVersion, Noto Sans CJK $TranslationFontsVersion"
    $typesetSays = (& "$pyDir\python.exe" -I $typesetRecipe versions | Out-String).Trim()
    if ($LASTEXITCODE -ne 0 -or $typesetSays -ne $typesetPins) {
        throw "scripts\typesetting_files.py prepares '$typesetSays', and the pins here are '$typesetPins': change them together."
    }
    $typesetClock = [Diagnostics.Stopwatch]::StartNew()
    $typesetDir = Join-Path $VendorOut "typesetting"
    & "$pyDir\python.exe" -I -X utf8 $typesetRecipe programs $typesetDir
    if ($LASTEXITCODE -ne 0) { throw "Fetching Tectonic and its fonts failed (scripts\typesetting_files.py programs)" }
    $pygmentsReq = Join-Path $Temp "pygments.txt"
    $PygmentsWheel | Set-Content $pygmentsReq -Encoding ascii
    $pygmentsDir = Join-Path $typesetDir "pygments"
    & "$pyDir\python.exe" -m pip install --no-warn-script-location --no-compile --target $pygmentsDir `
        --only-binary :all: --require-hashes --no-deps -r $pygmentsReq | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "pip refused or failed to install Pygments ($pygmentsReq)" }
    # pip's own pygmentize.exe names this computer's Python by its whole path.
    if (Test-Path "$pygmentsDir\bin") { Remove-Item "$pygmentsDir\bin" -Recurse -Force }
    & "$typesetDir\programs\pygmentize.cmd" -V | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Plantoir's own pygmentize does not run ($typesetDir\programs)" }
    & "$pyDir\python.exe" -I -X utf8 $typesetRecipe files $typesetDir (Join-Path $RepoRoot "support\typesetting\warm")
    if ($LASTEXITCODE -ne 0) { throw "Fetching the typesetting files failed (scripts\typesetting_files.py files)" }
    # The list of fonts names this computer's folders. typeset.py writes one of
    # the teacher's computer each time, so neither ships.
    Remove-Item "$typesetDir\fonts.conf" -Force
    if (Test-Path "$typesetDir\font-cache") { Remove-Item "$typesetDir\font-cache" -Recurse -Force }
    Write-Host ("Typesetting took {0:N0} s." -f $typesetClock.Elapsed.TotalSeconds)

    # Poppler (#1254, ruling 366): the two programs scripts\typeset.py runs,
    # the libraries beside them, and share\poppler, where a PDF's Chinese,
    # Japanese and Korean letters are looked up when it does not carry them.
    # Poppler looks for it from its own folder: ..\share\poppler.
    $popplerZip = Join-Path $Temp "poppler.zip"
    $popplerFetched = $false
    foreach ($popplerAddress in $PopplerUrls) {
        try {
            Fetch $popplerAddress $popplerZip $PopplerZipSha256 $ggbCurl
            $popplerFetched = $true
            break
        }
        catch {
            Write-Host "$popplerAddress did not give Poppler's pinned file ($($_.Exception.Message))" -ForegroundColor Yellow
            Remove-Item -LiteralPath $popplerZip -Force -ErrorAction SilentlyContinue
        }
    }
    if (-not $popplerFetched) { throw "No address gave Poppler's pinned file." }
    Assert-Sha256 $popplerZip $PopplerZipSha256 $PopplerZipLength
    $popplerWork = Join-Path $Temp "poppler"
    Expand-Archive $popplerZip -DestinationPath $popplerWork -Force
    $popplerFound = @(Get-ChildItem $popplerWork -Recurse -File -Filter "pdfinfo.exe")
    $popplerLetters = @(Get-ChildItem $popplerWork -Recurse -Directory -Filter "cMap")
    if ($popplerFound.Count -ne 1 -or $popplerLetters.Count -ne 1) {
        throw "Poppler's zip is not laid out as expected: $($popplerFound.Count) pdfinfo.exe, $($popplerLetters.Count) cMap folders."
    }
    $popplerDir = Join-Path $VendorOut "poppler"
    New-Item -ItemType Directory -Force "$popplerDir\bin", "$popplerDir\share" | Out-Null
    $popplerFrom = $popplerFound[0].DirectoryName
    Copy-Item "$popplerFrom\pdfinfo.exe", "$popplerFrom\pdftoppm.exe", "$popplerFrom\*.dll" "$popplerDir\bin"
    Copy-Item $popplerLetters[0].Parent.FullName "$popplerDir\share\poppler" -Recurse
    Copy-Item (Join-Path $RepoRoot "support\typesetting\licences\GPL-2") "$popplerDir\GPL-2"
    [IO.File]::WriteAllText("$popplerDir\README.txt", "Poppler $PopplerVersion (GNU GPL version 2 or 3). Source: $PopplerSource`n")
    # Through cmd: it says its version on standard error.
    $popplerSays = (& "$env:SystemRoot\System32\cmd.exe" /c "`"$popplerDir\bin\pdfinfo.exe`" -v 2>&1" | Out-String)
    if (-not $popplerSays.Contains("version $PopplerVersion")) { throw "Poppler does not run, or is another version: $popplerSays" }

    Write-Host ("Vendor phase took {0:N0} s." -f $vendorClock.Elapsed.TotalSeconds)

    # ---- Manifest ------------------------------------------------------------
    # Merged: a vendor-only run keeps the base keys it found.
    $fields = Get-BaseFields
    foreach ($key in $VendorPins.Keys) { $fields[$key] = $VendorPins[$key] }
    Write-RuntimeManifest $fields

    Write-Host ""
    Write-Host "[OK] Native runtime ready at $Runtime" -ForegroundColor Green
}
finally {
    Remove-Item $Temp -Recurse -Force -ErrorAction SilentlyContinue
}
