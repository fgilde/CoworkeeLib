"""Direct download links of the newest IDE extension release (tag ide-v*, not a prerelease) for the landing page and the IDE page.

The newest library release is a v* tag, so GitHub's /releases/latest does not reach the IDE assets: the build asks the API instead.
ide-release.yml rebuilds the site after every IDE release. Without network (or over the rate limit) the links fall back to the
releases page and the build still passes.
"""
import json
import os
import urllib.request

REPO = "fgilde/CoworkeeLib"
RELEASES = f"https://github.com/{REPO}/releases"


def newest(releases):
    """The newest published ide-v* release that carries both assets, as {version, page, vsix, zip}; else None."""
    for release in releases:
        if release.get("draft") or release.get("prerelease") or not release.get("tag_name", "").startswith("ide-v"):
            continue
        assets = {a["name"]: a["browser_download_url"] for a in release.get("assets", [])}
        vsix = next((url for name, url in assets.items() if name.endswith(".vsix")), None)
        zip_ = next((url for name, url in assets.items() if name.endswith(".zip")), None)
        if vsix and zip_:
            return {"version": release["tag_name"][len("ide-v"):], "page": release["html_url"], "vsix": vsix, "zip": zip_}
    return None


def _fetch():
    request = urllib.request.Request(f"https://api.github.com/repos/{REPO}/releases?per_page=100", headers={"Accept": "application/vnd.github+json"})
    if token := os.environ.get("GITHUB_TOKEN"):
        request.add_header("Authorization", f"Bearer {token}")
    try:
        with urllib.request.urlopen(request, timeout=15) as response:
            return json.load(response)
    except Exception as error:  # offline or rate limited: the build goes on with the fallback links
        print(f"ide hook: no release list ({error}); links point to the releases page")
        return []


def on_config(config):
    config["extra"]["ide"] = newest(_fetch()) or {"version": None, "page": RELEASES, "vsix": RELEASES, "zip": RELEASES}
    return config


def on_page_markdown(markdown, config, **kwargs):
    """The links <releases>?ide=vsix|zip|release and IDE_VERSION in a page become the values of the newest release
    (real addresses in the source, so link checkers accept the page as written)."""
    ide = config["extra"]["ide"]
    return (markdown.replace(f"{RELEASES}?ide=vsix", ide["vsix"]).replace(f"{RELEASES}?ide=zip", ide["zip"])
            .replace(f"{RELEASES}?ide=release", ide["page"]).replace("IDE_VERSION", ide["version"] or "?"))


if __name__ == "__main__":
    asset = lambda n: {"name": n, "browser_download_url": "u/" + n}
    rel = lambda tag, names, pre=False: {"tag_name": tag, "prerelease": pre, "html_url": "p/" + tag, "assets": [asset(n) for n in names]}
    both = ["Coworkee.VisualStudio-0.2.0.vsix", "coworkee-ide-0.2.0.zip"]
    assert newest([rel("v0.1.57", ["a.nupkg"]), rel("ide-v0.3.0", both, pre=True), rel("ide-v0.2.0", both)]) == \
        {"version": "0.2.0", "page": "p/ide-v0.2.0", "vsix": "u/Coworkee.VisualStudio-0.2.0.vsix", "zip": "u/coworkee-ide-0.2.0.zip"}
    assert newest([rel("ide-v0.2.0", both[:1])]) is None
    assert newest([]) is None
    print("ok")
