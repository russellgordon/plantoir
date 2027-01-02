// Where a file the browser asked for stands IN THE SITE, for the rows that
// judge "the site's own static/..." (#669, browser-checks/rendered_features.mjs).
//
// A website on Netlify or Cloudflare Pages is the whole of its address, so its
// player is at /static/abcjs/. One on GitHub Pages stands in a folder of its
// account's address, so the same file is at /ics3u-s1-2027/static/abcjs/. Read
// by the whole path of the address, the first real run there (2027-01-01)
// failed a tune that played from the site's own copy, and the rows that say
// "nothing was fetched before a press" could not have seen a fetch at all.
//
// `root` is the address of the site itself, ending in "/" (--base).
//
// No packages. Tested by test_site_path.mjs.

// The path below the site's own folder, starting with "/", or null for an
// address that is not in the site: another host, or the same host outside the
// site's folder (the account's other websites stand there).
export function pathInSite(address, root) {
  const asked = new URL(address)
  const site = new URL(root)
  if (asked.origin !== site.origin) return null
  if (!asked.pathname.startsWith(site.pathname)) return null
  return "/" + asked.pathname.slice(site.pathname.length)
}

// What is kept of an address on the site's host: its place in the site, or its
// whole path when it stands outside the site's folder, so it is never lost.
export function pathAsked(address, root) {
  return pathInSite(address, root) ?? new URL(address).pathname
}

// Whether an address asked for is this page's, both whole addresses. Netlify
// serves every page at a lower-case address, and a website published there asks
// for its pages so (build_site.py, plantoirServedCase), so the case is not
// compared; nor is ".html", which some hosts leave off.
export function isThePage(asked, page) {
  const one = new URL(asked)
  const other = new URL(page)
  const named = (address) => address.pathname.replace(/\.html$/i, "").toLowerCase()
  return one.origin === other.origin && named(one) === named(other)
}

// Listens to a page's answers and keeps those from one folder of the site
// ("/static/abcjs/"), each with its place in the site and its status.
export function answersFrom(folder, root) {
  const answered = []
  const listen = (response) => {
    const path = pathInSite(response.url(), root)
    if (path !== null && path.startsWith(folder)) answered.push({ path, status: response.status() })
  }
  return { answered, listen }
}
