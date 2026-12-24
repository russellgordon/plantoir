# Windows draft: backups

Text for a Windows run of `backups`, to be placed once the registries have Windows columns. Facts are from `contracts/course-management.json`; none was checked in the Windows app's views.

## Delete a backup

A deleted backup moves to the Recycle Bin. To bring it back, choose {{menu:editUndo}} while it is still in the Recycle Bin.

A backup that OneDrive keeps online only is asked about first. Deleting it moves it to OneDrive's own recycle bin, and Undo cannot bring it back. (`deleteBackup.oneDriveOnlineOnlyQuestion`)

A backup that another service keeps online only is asked about first too. Deleting it may not put it in the Recycle Bin, and Undo cannot bring it back. (`deleteBackup.anotherServiceOnlineOnlyQuestion`)

## The limit on backups

The limit is one setting, and it applies to every working folder. At the limit, the oldest backups Plantoir made by itself move to the Recycle Bin. (`backups.spaceLimit.alert.onWindows`)

## If it does not work

Back Up Now cannot save a copy while another program has one of the course's files open. The alert names the file. Close it there, then choose Try Again. (`backups.backUpNow.wording.heldByAnotherProgram`)
