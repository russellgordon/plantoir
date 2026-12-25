# Tree fifteen: the last reds of the PC's whole suite

**Written, not built.** The PC's run was of 470044627 (15 failed, one launcher check failed); this is on the frozen head b024d5292. Nine of the 15 were answered by branches joined since.

| Red | Why | Side | What was done |
| --- | --- | --- | --- |
| `test_web_switch.py`, `test_the_other_forms_show_no_switch` | It builds the Mac's Help book, which needs `hiutil`: "--mac needs hiutil, which comes with macOS" | test | Two tests: the Mac's book, skipped without `hiutil` as the other Help tests are, and the Windows book, which now runs on the PC |
| `test_verify_deploy_stop.py`, 7 of `SharingLegLineTests` (in the suite and as a launcher check) | It runs the Mac's `verify-deploy.sh` in `bash`, which on the PC is Windows' own `wsl.exe` stand-in | test | The condition `StopLegTests` in the same file has: not on Windows |
| `EveryQuestionWithFactsIsMadeByTheOneDialog` | Class Dates (#886) named the row's type, though `FactsQuestionDialog.TheFacts` draws its rows | product | The type is not named; the scan is as it was |
| `ADatesAlreadyRightStepLeftPartWayIsSaidAsPartWay`, `AStepLeftPartWayIsNeverTriedAgainAndIsSaidAsPartWay` | A put-back that failed once now goes in at Plantoir's own second try, with nothing said (`whenPuttingBackFails`, "The silent put-back is for every change", #1068, B2c) | test | The file stays in use (`EverythingStaysInUse`), so the step is truly left part way; the second test now holds the sentence too |
| `AFullDiskIsSaidWhereverItFilled("aPage", False)` | A folder that takes no new file was said to be a page in use | product | Already right at the frozen head (19d5b9b69) |

`EverythingStaysInUse` also refuses the put-back of a file the step took away, which is not there to be held open.
