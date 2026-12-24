# What the pinned llama.cpp archive holds (#779), and the look that compares a
# folder with it. Dot-sourced by fetch-llama.ps1, so a copy already in place is
# checked like a fresh download, and by publish.ps1, so nothing else is shipped.
#
# SHA-256 of every program and library in llama-b10435-bin-win-vulkan-x64.zip,
# read from the zip whose own SHA-256 fetch-llama.ps1 pins (2026-12-23). When
# the pin moves, these move with it.
$AssistantEngineContents = [ordered]@{
    'ggml-base.dll'                = 'e07d63751659a334405e0cfe3059b273bc5d3aeb60da802e06b85b9596f211da'
    'ggml-cpu-alderlake.dll'       = 'b93fdb4771e4a8e44d03efae1c5eda40d63d815a340ba5112bd4a5288621e315'
    'ggml-cpu-cannonlake.dll'      = 'aa4b3772bb9a5e9b34e769c5dec0727a573821cdf4841064aa62c69ee2a7eb13'
    'ggml-cpu-cascadelake.dll'     = 'bde1c02d3c1a8c72d147d06fdba5e4db61e84259c89799ce53639356f73d1731'
    'ggml-cpu-cooperlake.dll'      = '2a0f25ba4be229928d3641821ad386642ff8183611af08c12e054d85e65828ad'
    'ggml-cpu-haswell.dll'         = 'c5645d4baac85aed1072e4a8c6588b6503766e36b8e8de0e0d601589e5a7c99a'
    'ggml-cpu-icelake.dll'         = '3edddcb1b2016c0a6dbadeb1749f77aaee64e39106f83a5b245b35fa1684aeb5'
    'ggml-cpu-ivybridge.dll'       = '6b506d770b2aedbecfb8d0cc345b52f33c2d70d0d9984f5fb4790efbf691385c'
    'ggml-cpu-piledriver.dll'      = '32a8bd5251d09705d46770dbdfe7b050ef341517079d13524af3fed3bde3787c'
    'ggml-cpu-sandybridge.dll'     = '44a49211c5c4b0a829f8c09961a06e019d334f08bfbce6a6e4b8ccd88aad91be'
    'ggml-cpu-sapphirerapids.dll'  = '8d12fa690e74ddb1b1f3305e02ca131e90fde536be41630848af0cc1cb05c333'
    'ggml-cpu-skylakex.dll'        = 'bdbbecbfc1db4efff2656a30a9de15af67ad2219e02b6a7ef46e73d5f48bf4b5'
    'ggml-cpu-sse42.dll'           = '6390ce18db4871d167409344fe4a62137164e8c93d62f45f6cb8aba4f872e1ad'
    'ggml-cpu-x64.dll'             = 'ac17fd596a2a524d281142d78b2e26fe759efd70b3b7d198ffa96a6a723ed1d6'
    'ggml-cpu-zen4.dll'            = '12a5cff6c3675c7425f4235c788c59539d9074061271d123217b6724c3710c40'
    'ggml-rpc-server.exe'          = '7df5e858f139482a5d556a8a277a53b8cc89f94fca864c448305f844fe4ff618'
    'ggml-rpc.dll'                 = 'fd37b268be104657190f8e9219798eafd4d2e6f92211571293e5bd377937aed2'
    'ggml-vulkan.dll'              = '0070e1a44f3fb2642a19862c0b25ee514eac134c62b70b1be2f3e2b2dda8c708'
    'ggml.dll'                     = '1f7d514172686cc0469c4f27a8547cef2eebd2344b50452bda7ef258fbd95f4d'
    'libomp140.x86_64.dll'         = '4a20c1e5c115c29771a12324513eb109badac72180f79481527ad79d996ffb33'
    'llama-batched-bench-impl.dll' = '4aa135652954cfc58fddccc84620eb77a14f486438d2cedc964f3c3dc7e3ad37'
    'llama-batched-bench.exe'      = '59ea34ab296783680eda4023e41c7ff0e89b2c9c1f06a58f667a2a9ae6451d74'
    'llama-bench-impl.dll'         = '9fbf2982862a29c5ee19e1257bb12dfbbaf83069556b2a25da27bbcb90632d93'
    'llama-bench.exe'              = 'a5ac6580348f042c42b146115ac06abaf554a7aa77e00ea21047a022d038b713'
    'llama-cli-impl.dll'           = '692e0154398fbcb54028a8711ea996093c52060294f5efa6e6f6545d195322ec'
    'llama-cli.exe'                = '4289f2452393dab938e9fb50b9545d9ab146fec414047839a34c1f68a9ddd137'
    'llama-common.dll'             = '926ec02d6d57d9aec712a51d71cab8f46654bf35311319caeb29d7d1db7b0423'
    'llama-completion-impl.dll'    = 'd6a3a4c2c126cd71a8a0812a10df84239f62fd355dfd78e695f2131151b9bbda'
    'llama-completion.exe'         = '6774e9575f371462af6f2fff8d6e01399b778f9e1194a849e612bde4834b6863'
    'llama-fit-params-impl.dll'    = 'ad144b84e8a1e0086ed24bddee1777b96d8b9fd623e1b5099cc0bb30a6a51d76'
    'llama-fit-params.exe'         = '54da22356cbaa6c69f50dfff36acd699af74f511426f9578db9fc6f8488e4f3d'
    'llama-gemma3-cli.exe'         = '3fb13ca8ee09e554db776ee18d881d7b4e453e7166190dde823b10522611bf14'
    'llama-gguf-split.exe'         = '0465890afc56f1b3b2d4cf6377b947dd87baa24704fd5080149f0f4f90368211'
    'llama-imatrix.exe'            = 'fdab7d937931cb07f156e4a7daa14026c50435b5830dd6c950ef6b06e77bad33'
    'llama-llava-cli.exe'          = '3fb13ca8ee09e554db776ee18d881d7b4e453e7166190dde823b10522611bf14'
    'llama-minicpmv-cli.exe'       = '3fb13ca8ee09e554db776ee18d881d7b4e453e7166190dde823b10522611bf14'
    'llama-mtmd-cli.exe'           = '2625e526cfe0a0627e47aa170ecfa0e2a12bc4cba6a13ed9b1fee407816ee9a7'
    'llama-mtmd-debug.exe'         = 'f650a5c0701ebb962873800e440b6d274959918c2b9cbaa54cb25c392616ddef'
    'llama-perplexity-impl.dll'    = '084d6b818b2c598dd519107cc0718668a4f1ddef41dd5b98ea7625624f105a59'
    'llama-perplexity.exe'         = 'aa529a8c8f1835bfb5fc09e1c1a5bb085a6767a9d6ed2a0c6eea99b00a2ace43'
    'llama-quantize-impl.dll'      = 'a2f1794567c01b0119f8840222a45eb52579e54b3a140e49b53c164c197f449a'
    'llama-quantize.exe'           = '8939baa07144a80e2db410d8f55bbbef0bde2052c3904e96d516e74bf42ecd6b'
    'llama-qwen2vl-cli.exe'        = '3fb13ca8ee09e554db776ee18d881d7b4e453e7166190dde823b10522611bf14'
    'llama-results.exe'            = 'd6f759615d7df398d8300fd2b7cce212f85e365ff7d27484156d02c083640487'
    'llama-server-impl.dll'        = 'be3a20637ea3191a22d4921d6118aa39b1b5aca0b48bbd50d65cc9bbd550fa79'
    'llama-server.exe'             = '9c554aac54df3b2ceaa68fa96401928d794f2ba87f345bf4c04af1f1310f8e89'
    'llama-template-analysis.exe'  = '8a91c06a64acb67674e4cb68928436a321dfe1aaf3902f0405ff22097a1a3abe'
    'llama-tokenize.exe'           = 'abb56610d6a91357c767d49e5857615092ce09e412cd076c2305c1faafa7a05f'
    'llama-tts.exe'                = 'c992c51b8fc4eb12f3deed270c04a7276c0901299b122b86ca3e9f6125568717'
    'llama.dll'                    = '21b695c68bb975240450657f46528a033b4c5230f46c99afe9ffdcf235006d3a'
    'llama.exe'                    = '401a8a1a18dfdb1c1ffc7267bdeaad94d76a9d254073ce1c33b33a57ef976024'
    'mtmd.dll'                     = 'b16f896510698f66ca7f24e59ff7b6eecbeab56f5fba17d314e18b5f2186a09c'
}

# One line for each program or library in the folder that is not as the pinned
# archive has it: missing, different, or not in the archive at all. None: all is
# as pinned.
function Get-AssistantEngineDifferences([string]$folder) {
    $differences = @()
    foreach ($name in $AssistantEngineContents.Keys) {
        $path = Join-Path $folder $name
        if (-not (Test-Path -LiteralPath $path)) { $differences += "$name is missing"; continue }
        $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($sha -ne $AssistantEngineContents[$name]) { $differences += "$name is not the pinned one" }
    }
    if (Test-Path -LiteralPath $folder) {
        foreach ($file in Get-ChildItem -LiteralPath $folder -File) {
            if ($file.Extension -notin @('.exe', '.dll')) { continue }
            if (-not $AssistantEngineContents.Contains($file.Name)) { $differences += "$($file.Name) is not in the pinned archive" }
        }
    }
    ,$differences
}
