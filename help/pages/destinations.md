---
id: destinations
checked: 2.0.0
covers:
- mac-app/QuartzTeachers/Views/CourseSettings/PublishingChoiceView.swift
- mac-app/QuartzTeachers/Views/CourseSettings/CourseSettingsView.swift
- mac-app/QuartzTeachers/Views/CourseSettings/SectionSettingsView.swift
- mac-app/QuartzTeachers/Views/CourseSettings/CustomDomainField.swift
- mac-app/QuartzTeachers/Models/PublishingDestinations.swift
- mac-app/QuartzTeachers/Models/CourseConfiguration.swift
- contracts/app-rules.json
keywords:
- destination
- destinations
- where the site goes
- deploy to
- Cloudflare Pages
- Netlify
- GitHub
- GitHub Pages
- github.io
- folder
- redundancy
- second copy
- custom domain
- own domain
- school domain
- account
- not set up
description: Choose whether a course deploys to Cloudflare Pages, Netlify, GitHub Pages, or a folder on this {{machine}}. Add a second place, or use a domain of your own.
---
A course's sections can deploy to Cloudflare Pages, to Netlify, to GitHub Pages, or to a folder on this {{machine}}. You choose once for the course, in its settings, and every section of the course deploys there.

## The four places

- **Cloudflare Pages** puts each section's website on the web. It is where a new course deploys unless you choose otherwise, and the settings say of it:
  {{say:app-rules#publishingDestinations.sentences.cloudflareCaption}}
  See [Put your site online with Cloudflare Pages](page:cloudflare).
- **Netlify** also puts each section's website on the web. Its free plan has a monthly allowance that deploys use up. See [Set up Netlify](page:netlify).
- **GitHub Pages** puts each section's website on the web too. The settings say of it:
  {{say:app-rules#publishingDestinations.sentences.githubPagesCaption}}
  See [Deploy to GitHub Pages](page:github-pages).
- **A folder on this {{machine}}** receives the website's files, and you upload them to your school's web space yourself. It needs no account. See [Deploy to a folder for your school's web space](page:folder-deploy).

## Choose where the course deploys

1. In the sidebar, select the course. Its settings show.
2. Find the {{control:deployingPart}} part, and open {{control:deployingPartDeployTo}}.
3. Choose {{control:deployToCloudflarePages}}, {{control:deployToNetlify}}, {{control:deployToGitHubPages}}, or {{control:deployToAFolderOnThisMac}}. What the choice needs appears under it:
   - For Cloudflare Pages, a row named {{control:deployingPartAccountRow}}.
   - For Netlify, the same row, and a note about its free plan.
   - For GitHub Pages, a grey line about who can see the website's files, and the same row.
   - For a folder, a window for choosing it, the first time. The folder's location then shows beside {{control:deployingPartFolderField}}, with a {{control:deployingPartChooseFolderButton}} button.

{{picture:destinations-1}}
alt: The Deploying part of a course's settings with Deploy to open, showing the four places and the Also deploy to switches under it.

The next deploy of each section goes to the place you chose.

## The Account row

Plantoir uses one Cloudflare account, one Netlify account, and one GitHub account for all your courses. You set each up once, in Plantoir's settings, and never in a course. The **Account** row says whether that is done:

- **Connected.** The row names the service and says it is connected. Sections of this course can deploy there.
- **{{control:deployingPartAccountIDNotSetYet}}.** Something a deploy needs is missing, or the service refused your token. {{control:deployButton}} is greyed for the course's sections until it is put right.

For a moment the row may say neither, until Plantoir knows.

Press {{control:openSettings}} at the end of the row to open the {{control:plantoirSettingsDeployingPane}} pane of Plantoir's settings. The button beside the row's name, drawn as an i in a circle, explains the row.

[Put your site online with Cloudflare Pages](page:cloudflare), [Set up Netlify](page:netlify), and [Deploy to GitHub Pages](page:github-pages) say how to set an account up. A folder has no account, and no such row.

The {{control:newCourseOrClub}} {{sheet}} has the same choices of place, without the Account row.

## Deploy to a second place as well

Under {{control:deployingPartAlsoDeployTo}} there is one switch for each place other than the one you chose above. Most teachers leave them off.

1. Turn on a switch. What that place needs appears under it: the {{control:deployingPartAccountRow}} row for Cloudflare Pages, Netlify, or GitHub Pages, or the folder.
2. For a folder, choose it.

A deploy then sends the website to each place, one after another. If one of them cannot be reached, the others still receive it. The finished deploy lists each place that received the website.

## Use an address on a domain you own

A section's website can use an address on a domain that you or your school owns. An example is `ics3u.yourschool.ca`. Plantoir does not set the domain up. You set it up in Cloudflare or in Netlify first, so that the website already answers there. Then you tell Plantoir, so that it uses that address.

1. Select the course, and scroll to {{control:courseSettingsSectionSettingsPart}} at the end of its settings. Choose the section with the {{control:sectionSettingsFor}} button.
2. Open {{control:sectionSettingsAdvanced}}.
3. Type the domain in the {{control:sectionSettingsCustomDomain}} field. If you paste a whole address, Plantoir keeps only the domain.

After the section's next deploy, the link to the live website uses your domain. Leave the field empty to use the address that Cloudflare or Netlify gives.

What you type must be able to be an address. A space marks the field at once. With no dot, it is marked when you leave it. This line then shows under it:

{{say:shared-rules#courseSettingsWording.customDomainNotPossible}}

What you typed stays in the field while you correct it. If you choose another section, close {{control:sectionSettingsAdvanced}} or leave the course's settings first, it is dropped. The field then shows the last domain that could be an address, or is empty.

- A course that deploys to both Cloudflare Pages and Netlify has two fields, each named for its service. A domain typed for one is never used for the other.
- GitHub Pages and a folder on this {{machine}} have no field for a domain. For a course that deploys only to those, {{control:sectionSettingsAdvanced}} is empty.
- Each section has its own field, so two sections can have two addresses.

## If it does not work

- **The Account row says {{control:deployingPartAccountIDNotSetYet}}.** The account for that service is not set up in Plantoir's settings, or its token was refused. The choice is kept, and {{control:deployButton}} is greyed until the account is there. Press {{control:openSettings}}.
- **The domain field is marked.** What you typed has a space in it, or no dot, so it cannot be an address. Correct it in the field.
- **A banner above a section's website says its custom domain is not valid.** The section is deployed, and the domain saved for it cannot be an address. An earlier version of Plantoir could save one. The website is at the address the service gives. Press {{control:customAddressNotValidButton}} in the banner, then correct the domain or remove it, and the banner goes.
- **A course says Netlify and you never chose it.** A course made before these choices existed, and the example course, deploy to Netlify until you choose another place.
- **The website does not open at your domain.** Plantoir only uses the domain in its links. The domain must be set up in Cloudflare or Netlify.
- **A change here did not take effect.** A deploy uses the settings as they are when it starts. Deploy again.

[Your site's address](page:site-address) says how the address that the service gives is made.
