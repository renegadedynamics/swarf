#!/usr/bin/env bash
# Builds Swarf's macOS release (release-0.1.0.md, A3): Swarf.app from a self-contained publish, then Velopack's
# installer (.pkg), portable zip and update package. Used by release.yml's macos job, and by hand on a Mac.
#
#   packaging/macos/pack.sh <version> <publish folder> <output folder> <osx-arm64 | osx-x64>
#
#   dotnet publish src/Kerf.Swarf.Desktop -c Release -r osx-arm64 --self-contained -p:Version=0.1.0 -o publish
#   packaging/macos/pack.sh 0.1.0 publish releases osx-arm64
#
# Two packages, one for each kind of Mac, which mustn't collide in a release and must each update from its own feed
# (release-0.1.0.md, "The platforms"):
#   osx-arm64  Apple silicon, on Velopack's default osx channel: Swarf-osx-Setup.pkg, Swarf-osx-Portable.zip and
#              releases.osx.json, the names 0.1 shipped with, which the copies already installed read.
#   osx-x64    Intel, on a channel of its own, osx-x64: Swarf-osx-x64-Setup.pkg, Swarf-osx-x64-Portable.zip and
#              releases.osx-x64.json. The installed app reads its channel from its own package, so it updates from
#              that feed with nothing named in the app (Updates.cs).
# The Intel build is published on an Apple-silicon Mac (cross-compiled) and its command line run under Rosetta 2 for the
# check below, which fails if Rosetta isn't there rather than skip it.
#
# Signing and notarisation, when these are set (all three, or none):
#   SWARF_SIGN_APP      the Developer ID Application identity, "Developer ID Application: Name (TEAMID)"
#   SWARF_SIGN_INSTALL  the Developer ID Installer identity, for the .pkg
#   SWARF_NOTARY        a notarytool keychain profile (xcrun notarytool store-credentials)
# and optionally SWARF_KEYCHAIN, the keychain holding them (CI's own). SWARF_REQUIRE_SIGNING=1 makes an unsigned build
# an error: a release must never ship unsigned by accident.
#
# vpk 1.2.161 must be on PATH, or VPK set to it.
set -euo pipefail

if [[ $# -ne 4 ]]; then
  echo "usage: $0 <version> <publish folder> <output folder> <osx-arm64 | osx-x64>" >&2
  exit 2
fi
version=$1
publish=$(cd "$2" && pwd)
mkdir -p "$3"
out=$(cd "$3" && pwd) # absolute: the checks below read it from other folders
runtime=$4
here=$(cd "$(dirname "$0")" && pwd)
root=$(cd "$here/../.." && pwd)
vpk=${VPK:-vpk}

fail() { echo "pack.sh: $*" >&2; exit 1; }

# What each architecture is called by the tools, and the package's channel and file names (see the top).
case "$runtime" in
  osx-arm64) machine=arm64;  kind="Apple silicon"; channel=osx     ;;
  osx-x64)   machine=x86_64; kind="Intel";         channel=osx-x64 ;;
  *) fail "the architecture is osx-arm64 or osx-x64, not $runtime." ;;
esac
# Runs one of the package's programs as its own architecture: an Intel one under Rosetta 2 on an Apple-silicon Mac.
native() {
  if [[ $machine == x86_64 && "$(uname -m)" == arm64 ]]; then arch -x86_64 "$@"; else "$@"; fi
}

[[ -x "$publish/Swarf" ]] || fail "$publish has no Swarf program: publish src/Kerf.Swarf.Desktop for $runtime, self-contained."
[[ -x "$publish/cli/swarf" ]] || fail "$publish has no cli/swarf: the command line goes in the install (C21)."
# Self-contained: the runtime is in the folder, so Swarf runs on a Mac with no .NET.
[[ -f "$publish/libcoreclr.dylib" ]] || fail "$publish isn't self-contained (no libcoreclr.dylib): publish with --self-contained."
# The publish is the architecture asked for, all through: a package for one kind of Mac holding the other's program
# would install and then not start.
for binary in "$publish/Swarf" "$publish/cli/swarf" "$publish/libcoreclr.dylib" "$publish/libSkiaSharp.dylib"; do
  [[ -f "$binary" ]] || fail "$publish has no $(basename "$binary")."
  [[ "$(lipo -archs "$binary")" == *"$machine"* ]] ||
    fail "$(basename "$binary") is $(lipo -archs "$binary"), not $machine: publish for $runtime."
done
[[ "$(lipo -archs "$publish/Swarf")" == "$machine" ]] || fail "Swarf is $(lipo -archs "$publish/Swarf"), not $machine only."
# The x64 command line is run under Rosetta 2 on an Apple-silicon Mac (CI's): without Rosetta that check can't run, and
# is never skipped.
if [[ $machine == x86_64 && "$(uname -m)" == arm64 ]] && ! arch -x86_64 /usr/bin/true 2>/dev/null; then
  fail "Rosetta 2 isn't installed, so the Intel build's command line can't be run to check it (softwareupdate --install-rosetta --agree-to-license)."
fi

# The release's numbers for macOS's short version (0.1.0-rc.1 → 0.1.0): it allows only digits and dots.
short=${version%%[-+]*}
[[ "$short" =~ ^[0-9]+(\.[0-9]+){0,2}$ ]] || fail "the version $version doesn't start with numbers macOS can show."

signing=0
if [[ -n "${SWARF_SIGN_APP:-}${SWARF_SIGN_INSTALL:-}${SWARF_NOTARY:-}" ]]; then
  [[ -n "${SWARF_SIGN_APP:-}" && -n "${SWARF_SIGN_INSTALL:-}" && -n "${SWARF_NOTARY:-}" ]] ||
    fail "SWARF_SIGN_APP, SWARF_SIGN_INSTALL and SWARF_NOTARY go together: a half-signed release would be refused by Gatekeeper."
  signing=1
elif [[ "${SWARF_REQUIRE_SIGNING:-0}" == 1 ]]; then
  fail "SWARF_REQUIRE_SIGNING is set but there's nothing to sign with (SWARF_SIGN_APP, SWARF_SIGN_INSTALL, SWARF_NOTARY)."
else
  echo "pack.sh: WARNING: unsigned and not notarised. Gatekeeper will refuse it on another Mac; for trying here only." >&2
fi

work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT

# ----- Icons: the app's from the 1024 px logo, the graph's from its document icon (tools/logo.py made both).
icns() { # <source png> <output .icns>
  local set="$work/$(basename "$2" .icns).iconset"
  mkdir -p "$set"
  for size in 16 32 128 256 512; do
    sips -z $size $size "$1" --out "$set/icon_${size}x${size}.png" >/dev/null
    sips -z $((size * 2)) $((size * 2)) "$1" --out "$set/icon_${size}x${size}@2x.png" >/dev/null
  done
  iconutil -c icns "$set" -o "$2"
}

# ----- Swarf.app: the publish as Contents/MacOS, with the Info.plist and icons.
app="$work/Swarf.app"
mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
cp -R "$publish/." "$app/Contents/MacOS/"
sed -e "s/<string>VERSION<\/string>/<string>$version<\/string>/" -e "s/<string>SHORT_VERSION<\/string>/<string>$short<\/string>/" \
  "$here/Info.plist" > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist" >/dev/null || fail "the Info.plist isn't valid."
! grep -q ">VERSION<\|>SHORT_VERSION<" "$app/Contents/Info.plist" || fail "the Info.plist's version wasn't filled in."
icns "$root/assets/logo/swarf-1024.png" "$app/Contents/Resources/Swarf.icns"
icns "$root/assets/logo/swarf-document-1024.png" "$app/Contents/Resources/SwarfDocument.icns"
# Windows' icons and the like aren't wanted in the bundle.
rm -f "$app/Contents/MacOS/"*.ico

# ----- Velopack: the .pkg, the portable zip and the update package; signed and notarised when asked.
args=(pack --packId Swarf --packVersion "$version" --packDir "$app" --mainExe Swarf --packTitle Swarf
      --packAuthors "Swarf contributors" --bundleId uk.co.renegadedynamics.swarf --runtime "$runtime" --channel "$channel"
      --icon "$app/Contents/Resources/Swarf.icns" --signEntitlements "$here/Swarf.entitlements" --outputDir "$out")
if [[ $signing == 1 ]]; then
  args+=(--signAppIdentity "$SWARF_SIGN_APP" --signInstallIdentity "$SWARF_SIGN_INSTALL" --notaryProfile "$SWARF_NOTARY")
  [[ -n "${SWARF_KEYCHAIN:-}" ]] && args+=(--keychain "$SWARF_KEYCHAIN")
fi
"$vpk" "${args[@]}"

# ----- Checks: what was made, and (signed) that Gatekeeper accepts it, as a Mac that has never seen Swarf would.
pkg="$out/Swarf-$channel-Setup.pkg"
portable="$out/Swarf-$channel-Portable.zip"
[[ -f "$pkg" && -f "$portable" ]] || fail "Velopack didn't make $(basename "$pkg") and $(basename "$portable") in $out."
[[ -f "$out/releases.$channel.json" ]] || fail "Velopack didn't make releases.$channel.json, the feed this package's copies update from."
# The installer must install on this kind of Mac: the hostArchitectures productbuild writes from the binaries, read from
# the package itself. It lists both (x86_64,arm64: Velopack's updater, UpdateMac, is universal, and Velopack writes the
# installer's Distribution itself), so neither installer refuses the other kind of Mac. Then macOS refuses to open the
# Apple-silicon app on an Intel Mac, saying so, and the Intel app on Apple silicon runs under Rosetta and says so itself
# (Program.cs): the guide says which to choose (start/install).
dist="$work/distribution"
mkdir -p "$dist"
(cd "$dist" && xar -xf "$pkg" Distribution)
hosts=$(sed -n 's/.*hostArchitectures="\([^"]*\)".*/\1/p' "$dist/Distribution")
[[ ",$hosts," == *",$machine,"* ]] || fail "the installer would install on '${hosts:-?}', not on $kind Macs ($machine)."
check="$work/check"
mkdir -p "$check"
ditto -x -k "$portable" "$check"
made="$check/Swarf.app"
[[ "$(/usr/libexec/PlistBuddy -c 'Print :CFBundleIdentifier' "$made/Contents/Info.plist")" == uk.co.renegadedynamics.swarf ]] ||
  fail "the packed app lost its bundle id."
[[ -f "$made/Contents/Resources/SwarfDocument.icns" ]] || fail "the packed app lost the graph's icon."
[[ -x "$made/Contents/MacOS/cli/swarf" ]] || fail "the packed app lost the command line."
[[ "$(lipo -archs "$made/Contents/MacOS/Swarf")" == "$machine" ]] || fail "the packed app isn't $machine."
native "$made/Contents/MacOS/cli/swarf" ops box >/dev/null || fail "the packed command line doesn't run ($machine)."

if [[ $signing == 1 ]]; then
  codesign --verify --deep --strict "$made" || fail "the app's signature doesn't verify."
  spctl --assess --type execute "$made" || fail "Gatekeeper refuses the app."
  xcrun stapler validate "$made" || fail "the app has no notarisation ticket stapled."
  pkgutil --check-signature "$pkg" >/dev/null || fail "the installer isn't signed."
  spctl --assess --type install "$pkg" || fail "Gatekeeper refuses the installer."
  xcrun stapler validate "$pkg" || fail "the installer has no notarisation ticket stapled."
  echo "pack.sh: signed, notarised and accepted by Gatekeeper."
fi
echo "pack.sh: made $pkg and $portable, for $kind Macs ($runtime, channel $channel)."
