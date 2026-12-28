#!/usr/bin/env python3
"""
The one place Plantoir's own Python opens a web address (#1228).

On Windows an https address is trusted when WINDOWS trusts it. Windows keeps
only some root certificates on the disk and fetches another from Windows
Update the first time its own check meets a site that needs it. Python's
default check copies the roots already on the disk and never makes Windows
fetch one, so on a little-used PC it refused geogebra.org and PhET with
"unable to get local issuer certificate" and the build stopped. So on Windows
the certificate is checked by Windows itself, through the `truststore` package
that runtime\\python carries (windows-app/Vendor/fetch-runtime.ps1,
$PythonWheels). Nothing is retried, and there is no second, weaker way: a
certificate Windows refuses is refused here, and a runtime without the package
fails.

Everywhere else (the Mac's website builder) this is urllib as it always was.

Every script asks through `open_address` or `opener`;
scripts/test_https_trust.py fails for one that opens its own. The reasons and
what was rejected: documentation/12-windows-app.md -> "Windows checks the
certificates".
"""

import os
import ssl
import urllib.request


def on_windows() -> bool:
    return os.name == "nt"


def windows_context() -> ssl.SSLContext:
    """
    A context whose certificates Windows checks, the site's name included.

    NEVER SHARED BETWEEN THREADS, and never kept: every address and every
    opener gets a new one. While it connects, the package turns this context's
    own check off so that it can ask Windows instead, then turns it back on. A
    second thread using the same context at that moment would depend on the
    package's lock alone to be checked at all, and deploy.py uploads on five
    threads.
    """
    # Imported here and not above: only Windows' runtime carries it, and a
    # script that never opens an address must load on a Python without it.
    import truststore

    return truststore.SSLContext(ssl.PROTOCOL_TLS_CLIENT)


def open_address(request, data=None, *, timeout):
    """urllib.request.urlopen, trusting what this computer's system trusts."""
    if on_windows():
        return urllib.request.urlopen(request, data=data, timeout=timeout, context=windows_context())
    return urllib.request.urlopen(request, data=data, timeout=timeout)


def opener(*handlers):
    """urllib.request.build_opener, trusting what this computer's system trusts."""
    if on_windows():
        handlers = (*handlers, urllib.request.HTTPSHandler(context=windows_context()))
    return urllib.request.build_opener(*handlers)
