"""Resolve the GitHub package version before running a release build."""

import os
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET


def resolve(channel, ref, run_number):
    if ref == "refs/heads/master":
        return f"0.0.0-{channel}.{run_number}"

    # No build metadata: '+' is not valid in a Docker image tag.
    number = r"(?:0|[1-9][0-9]*)"
    identifier = rf"(?:{number}|[0-9]*[a-zA-Z-][0-9a-zA-Z-]*)"
    match = re.fullmatch(
        rf"refs/tags/v({number}\.{number}\.{number})(?:-({identifier}(?:\.{identifier})*))?",
        ref,
    )
    if not match:
        sys.exit("Expected master or a v-prefixed SemVer tag without build metadata.")
    prerelease = match[2] or ""
    if (channel == "beta") != prerelease.startswith("beta"):
        sys.exit("Tag does not match this release channel.")

    version = ref.removeprefix("refs/tags/v")
    props = ET.parse(Path(__file__).resolve().parents[2] / "versions.props")
    for key in ("JiaowuBackendVersion", "JiaowuFrontendVersion", "JiaowuSwaggerVersion"):
        if props.findtext(f"PropertyGroup/{key}") != version:
            sys.exit(f"{key} must match the release tag.")
    return version


if __name__ == "__main__":
    print(resolve(sys.argv[1], os.environ["GITHUB_REF"], os.environ["GITHUB_RUN_NUMBER"]))
