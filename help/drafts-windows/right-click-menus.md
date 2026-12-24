# Windows draft: right-click-menus

Rulings 209.17 and 210, written on `issue/209-p7-menus-win` (#1014): on Windows a row's menu now leaves out an item that cannot be used, and carries no line giving a reason, as on the Mac. So the page's paragraph under "An item that is missing" is no longer in a Mac run, and Windows needs no text of its own there. The earlier draft, which said Windows greys such items and adds reason lines, is withdrawn.

Differences on Windows as the page stands, read from that branch's code (the app was not run):

- Under "A course you teach": Rename opens a dialog. The row does not become a field.
- Under "A course you teach", the assistant run: Windows has no Set Up an Assistant… item (#903). With no assistant installed, a course's menu has no Revise With. There is no GitHub Copilot item.
- For a Windows list of a course's menu: it starts with Open in Obsidian, and Revise With comes after Copy a Page. The last items are Show in File Explorer and Open in Terminal, then Remove. The page claims no order there.
