"""Compare validated UMA plugin builds with the same source inputs (Python 3.10+)."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import tarfile


def require(condition, message):
    if not condition:
        raise ValueError(message)


def inspect_package(path):
    """Read Unity's GUID directories without extracting untrusted paths."""
    entries = {}
    with tarfile.open(path, "r|gz") as archive:
        for item in archive:
            if item.isdir():
                continue
            name = item.name.removeprefix("./")
            require(item.isfile() and re.fullmatch("[0-9a-f]{32}/(asset|asset[.]meta|pathname)", name), name)
            guid, key = name.split("/")
            record = entries.setdefault(guid, {})
            require(key not in record, f"{path}: duplicate {name}")
            data = archive.extractfile(item).read()
            if key == "pathname":
                record[key] = data.decode("utf-8-sig").rstrip("\0\n\r")
            elif key == "asset.meta":
                require(re.search(rb"^guid: " + guid.encode() + rb"\s*$", data, re.M), name)
                record[key] = (len(data), hashlib.sha256(data).hexdigest())
            else:
                record[key] = (len(data), hashlib.sha256(data).hexdigest())
                if data.lstrip().startswith(b"{") and b'"ownedPaths"' in data[:8192]:
                    record["json"] = data

    records = {entry["pathname"]: (guid, entry) for guid, entry in entries.items()}
    require(len({key.casefold() for key in records}) == len(entries), f"{path}: duplicate paths")
    manifests = [name for name in records if name.endswith("/UMAContentManifest.json")]
    require(len(manifests) == 1, f"{path}: {manifests}")
    manifest_path, = manifests
    manifest_guid, entry = records[manifest_path]
    manifest = json.loads(entry["json"])
    root = manifest["installRoot"]
    require(root + "/UMAContentManifest.json" == manifest_path, path)
    require(sorted(manifest["ownedPaths"]) == sorted(records), f"{path}: ownership mismatch")
    require(set(manifest["requiredPaths"]).issubset(records), f"{path}: missing requirements")
    require(len(manifest["assets"]) + 1 == len(records), f"{path}: record count")
    assets = {}
    for asset in manifest["assets"]:
        name = asset["path"]
        require(name not in assets and name.startswith(root + "/"), name)
        require(all(part and not part.startswith(".") and not part.endswith("~")
                    for part in name.split("/")) and "\\" not in name, name)
        guid, record = records[name]
        require(asset["guid"] == guid, name)
        require((asset["metaBytes"], asset["metaSha256"]) == record["asset.meta"], f"{name}: metadata")
        require((asset["bytes"], asset["sha256"]) == record.get("asset", (0, "")), f"{name}: payload")
        assets[name] = asset
    manifest["assets"] = assets
    manifest["ownedPaths"].sort()
    manifest["manifestGuid"] = manifest_guid
    return manifest, entries.keys()


def read_build(directory):
    result = {}
    guids = set()
    for package in sorted(directory.glob("*.unitypackage")):
        manifest, members = inspect_package(package)
        require(not guids.intersection(members), f"{package}: shared GUIDs")
        guids.update(members)
        result[package.name] = manifest
    return result


def compare(first, second):
    require(set(first) == set(second), f"Different package lists: {set(first) ^ set(second)}")
    failures = []
    for name, expected in first.items():
        other = second[name]
        for key in set(expected) | set(other):
            if expected.get(key) == other.get(key):
                continue
            if key == "assets":
                for path in set(expected[key]) | set(other[key]):
                    if expected[key].get(path) != other[key].get(path):
                        failures.append(f"{name}: asset differs: {path}")
            else:
                failures.append(f"{name}: {key} differs")
    require(not failures, "\n".join(failures))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("unity", type=Path)
    parser.add_argument("powershell", type=Path)
    parser.add_argument("--selected", type=Path, action="append", default=[])
    args = parser.parse_args()
    unity = read_build(args.unity)
    require(len(unity) == 15, "Expected all five parents and ten companions")
    compare(unity, read_build(args.powershell))
    for directory in args.selected:
        selected = read_build(directory)
        require(selected, f"Empty selected build: {directory}")
        compare({name: unity[name] for name in selected}, selected)
    for name, manifest in unity.items():
        print(f"PASS {name}: {manifest['installRoot']} ({len(manifest['ownedPaths'])} entries)")


if __name__ == "__main__":
    main()
