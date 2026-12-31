---
id: site-address
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/Section/WebsiteAddressAtDeploySheet.swift
- mac-app/QuartzTeachers/Views/Console/WebsiteAddressQuestionSheet.swift
- mac-app/QuartzTeachers/Models/WebsiteAddressAtDeploy.swift
- scripts/deploy.py
- mac-app/QuartzTeachers/Models/RollOverFromTheMenu.swift
- contracts/shared-rules.json
keywords:
- site address
- web address
- URL
- link
- surname
- last name
- site name
- name taken
- already taken
- pages.dev
- netlify.app
- github.io
- GitHub Pages
- school year
- new address
- roll over
- second website
description: What the address of a section's website is made from, when Plantoir asks for your last name, and what to do when Netlify says a name is taken.
---
Each section's website has an address of its own, and the address comes from a name given to the website at its first deploy. This page says what the name is made from and which questions Plantoir asks about it.

A section that deploys to a folder on this {{machine}} has no such name, and is asked none of these questions.

## What the name is made from

Plantoir puts four things together, with hyphens between them:

| Part | Example |
|---|---|
| The course's code, in small letters | `mcv4u` |
| The letter s and the section's number | `s1` |
| The calendar year at the first deploy | `2026` |
| Your last name | `quillfeather` |

Together they make `mcv4u-s1-2026-quillfeather`. On Netlify the website's address ends in `netlify.app`. On Cloudflare Pages it ends in `pages.dev`.

On GitHub Pages the address starts with your GitHub account's name and `github.io`, and the website's name comes last: `quillfeather.github.io/mcv4u-s1-2026-quillfeather`.

On Cloudflare Pages or GitHub Pages, a section can get a second website in the same calendar year when you roll it over. Its name then ends with a short word you choose, such as **mcv4u-s1-2026-quillfeather-fall**.

## Your last name

Plantoir asks for your last name before the first deploy that gives a website its name. It makes the address one that students and families recognise, and keeps it apart from other teachers' websites for the same subject. Plantoir asks this once for each working folder, and keeps the answer on this computer.

- For Netlify, the {{control:websiteAddressSheetLastNameField}} field is in the {{sheet}} that asks for the address.
- For Cloudflare Pages or GitHub Pages, a {{sheet}} titled {{control:lastNameSheetTitle}} asks for it alone. Type it and press {{control:websiteAddressSheetDeployButton}}.

Only the letters go in the address. Capitals become small letters, and accents, spaces and hyphens are left out.

## Netlify asks for the address

At a section's first deploy to Netlify, a {{sheet}} opens before anything is built or sent. For Section 2 its title is {{say:shared-rules#websiteAddress.words.chooseTitle ; section = 2}}.

1. If the {{sheet}} has a {{control:websiteAddressSheetLastNameField}} field, type your last name. The address follows it as you type.
2. Read the name in the {{control:websiteAddressSheetAddressField}} field. Plantoir has filled it in from the four parts above. Keep it, or type another. You may put your school's initials in front.
   {{say:shared-rules#websiteAddress.words.addressCannotBeUsed}}
3. Read the line under the field. It shows the whole address that students will open.
4. Press {{control:websiteAddressSheetDeployButton}}. The button is greyed until the {{sheet}} has what it needs.

{{control:cancel}} deploys nothing and changes nothing.

{{picture:site-address-1}}
alt: The {{sheet}} that asks for a section's website address at a first deploy to Netlify, with the suggested name in the Website address field.

## If someone else on Netlify has the name

Names on Netlify are shared by everyone who uses it, anywhere in the world. If another site has the name, a {{sheet}} titled {{control:websiteAddressTakenSheetTitle}} opens during the deploy, with a number already added to the end of the name, such as `-01`.

1. Keep the name with its number, or add your school's initials to make it different.
2. Press {{control:websiteAddressSheetUseButton}}. The deploy carries on.

{{control:websiteAddressSheetStopButton}} ends the deploy instead.

## Cloudflare Pages asks no name

For Cloudflare Pages, Plantoir makes the name from the same four parts and does not ask you about it. The address is the one Cloudflare gives that name, and the finished deploy shows it.

If your Cloudflare account already has a website with that name, because the section was deployed before, Plantoir uses that website again.

## GitHub Pages asks only when the name is in use

For GitHub Pages, Plantoir makes the name from the same four parts and does not ask you about it.

There is one exception. If your GitHub account already has a repository of that name, a {{sheet}} titled {{say:shared-rules#githubPages.nameTaken.sheet.title}} opens during the deploy. A name with a number at its end, such as `-2`, is already filled in. Keep it or type another. Then press {{control:websiteAddressSheetUseButton}}. Plantoir never changes a repository that it did not make.

## After the first deploy

- Plantoir remembers each section's website. Later deploys of the section ask nothing about the address, and go to the same one. If a section's website is deleted at Netlify, the next deploy asks for a new address.
- The year in the name is the year of the first deploy. Plantoir does not change it afterwards.
- Changing a course's code does not change the address. See [Rename or remove a course](page:rename-remove).

## A new address for a new class

A section can be used again for a new class. You then choose between two addresses: {{say:assist-wording#wording.menuRollOverNewWebsite}} and {{say:assist-wording#wording.menuRollOverKeepWebsite}}. With a new address, the website the last class used stays as it is. The new website is made the next time the section is deployed. See [Roll over to a new class](page:roll-over).

## An address on a domain you own

A section can use an address on a domain that you or your school owns, in place of the one Netlify or Cloudflare gives. A website on GitHub Pages cannot. [Choose where a section deploys](page:destinations) says where to type it and what must be set up first.

When you roll a section over to a new address, Plantoir asks what should happen to its custom domain. You keep it, change it or remove it.

These pages take you through a first deploy from the start:

- [Put your site online with Cloudflare Pages](page:cloudflare)
- [Set up Netlify](page:netlify)
- [Deploy to GitHub Pages](page:github-pages)
