# Windows draft: right-click-menus

Rulings 209.17 and 210, written on `issue/209-p7-menus-win` (#1014): on Windows a row's menu now leaves out an item that cannot be used, and carries no line giving a reason, as on the Mac. So the page's paragraph under "An item that is missing" is no longer in a Mac run, and Windows needs no text of its own there. The earlier draft, which said Windows greys such items and adds reason lines, is withdrawn.

Still to check on Windows when that branch merges, from `windows-app/Plantoir/Views/SidebarPane.xaml.cs` (the app was not run): the items of each row against the page's lists, one by one, and the order of a course's menu (it started with Open in Obsidian, with Revise With not first).
