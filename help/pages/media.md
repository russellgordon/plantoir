---
id: media
checked: 2.0.0
covers:
- support/agent_guidance/skills/plantoir-page-authoring/SKILL.md
- contracts/shared-rules.json
- contracts/app-rules.json
- scripts/build_site.py
keywords:
- picture
- pictures
- image
- images
- photo
- photos
- PDF
- attach a file
- file
- Media folder
- video file
- picture not showing
- file too large
- enlarge a picture
- larger
- zoom
- file left off the website
- 25 MB
description: Put pictures, PDFs and other files in the Media folder, show or link them from a page, and know which files reach the website.
---
Pictures, PDFs and video files of your own go in the course's Media folder. A page then shows a file or links to it. This page gives the steps and the forms to type.

## Put a file on a page

1. Copy the file into the Media folder. Use only letters, digits, spaces and hyphens in the file's name.
2. In Obsidian, open the page and type one of the forms listed below.
3. In Plantoir, preview the section and look at the page. If a preview is already running, choose {{menu:rebuildPreview}}.

{{picture:media-1}}
alt: A page in Obsidian showing a picture that is kept in the Media folder, with the Media folder marked in the file list.

## The forms to type

- `![[name.png]]` shows a picture.
- `![[name.png|300]]` shows the picture at a width, here 300 points.
- `![description](Media/name.png)` shows the picture and carries a description of it.
- `![[name.pdf]]` shows a PDF in a frame on the page.
- `![[name.pdf#page=3]]` opens it at a page, here page 3.
- `[[name.pdf|words]]` is a link to the PDF. Students see the words.
- `![[name.mp3]]` shows a player for a sound file.
- `![words](Media/name.pdf)` shows the PDF in its frame too, as the form with double brackets does.
- `![words](Media/name.mp3)` shows the sound file's player in the same way.
- `![[clip.mp4]]` shows a video file of your own.
- `![[clip.mp4|400]]` shows the video at a width, here 400 points.

The description is for students who cannot see the picture. A width works in the form with a description too, for a picture or a video: `![description|300](Media/name.png)`.

A sound file or a PDF can carry words too: `![[name.pdf|words]]` or `![words](Media/name.pdf)`. A screen reader says the words, or the file's name if you type none.

## A student can open a picture larger

A page often shows a picture smaller than it really is, such as a screenshot of a whole window. On the class website, a student can open such a picture larger.

{{mac}}
- The student clicks the picture. With the keyboard on the picture, Return or Space does the same.
- The picture opens over the page. A button named {{say:shared-rules#pictureEnlarger.words.close}} sits above it.
- A click anywhere, or the Escape key, puts the picture away. The page is where the student left it.
{{/mac}}

{{windows}}
- The student clicks the picture. With the keyboard on the picture, Enter or Space does the same.
- The picture opens over the page. A button named {{say:shared-rules#pictureEnlarger.words.close}} sits above it.
- A click anywhere, or the Escape key, puts the picture away. The page is where the student left it.
{{/windows}}

There is nothing to turn on, and nothing to type. A picture opens larger only when there is something to gain:

- A picture already shown at its real size, or close to it, does not open.
- A small icon does not open.
- A picture that is a link keeps its link.
- A diagram, a graph, a GeoGebra sketch or a simulation is not a picture, and does not open this way.

A screen reader names the picture by its description, so use the form that carries one.

## What to know about the Media folder

- **A file goes to the website only when a page students can see uses it.** A page uses a file when it shows the file or links to it. A file that no such page uses stays off the website.
- **A hidden page's files stay off too.** An answer key linked only from a hidden page is not on the website. It goes there when you publish the page and deploy the section.
- **Naming a file is not using it.** A page that only mentions a file's name in its text does not send the file.
- **A preview follows the same rule.** A preview holds the files a deploy would send, and no others.
- **The rule covers every folder.** A PDF or a picture kept beside a page, outside Media, is treated the same way.
- **Media is not in the website's sidebar.** Plantoir looks after the folder itself. Students reach a file through the page that shows it or links to it.
- **Copy the file in.** Do not point a page at a picture on another website, or at a file somewhere else on your {{machine}}. Copy the picture into Media and show it from there.
- **Do not remove or rename the folder.** If Media goes missing, pictures stop appearing on the website, and the section's {{control:problemsTab}} tab says so. See [The Problems tab](page:problems).

## Large files

Cloudflare Pages refuses any single file larger than 25 MB. A deploy to Cloudflare Pages that holds such a file is refused, and the section's {{control:problemsTab}} tab names the file.

GitHub Pages has a limit too, of 100 MB for any single file.

Make the file smaller, or take it off the pages that use it, and deploy again. A video can go on YouTube instead of in Media: see [Put a video on a page](page:videos).

## If it does not work

- **The picture is missing from the preview.** Check that the file is in Media and that the name on the page matches the file's name, with its ending.
- **The picture shows in the preview but students do not see it.** The section has not been deployed since you added it. See [Deploy a section](page:deploy).
- **A file is missing from the website, and no page shows it.** Only a file that a page students can see uses is sent. Link to the file from a published page, then deploy the section.
- **A web page of your own, kept in Media, shows without one of its pictures.** Plantoir sends the files your web page shows or links to. It does not read a program that the web page runs. Link to the picture from the web page itself as well.
- **The page itself is missing.** It is not published for that section. See [Publish or hide pages for a section](page:publish-pages).
