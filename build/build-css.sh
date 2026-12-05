#!/usr/bin/env bash
# Rebuilds src/Klyroo.Spreadsheet/wwwroot/klyroo-spreadsheet.css: the Tailwind theme variables and the utility classes that the Razor and C# sources
# of src/Klyroo.Spreadsheet use, without the preflight (klyroo.css of Klyroo.UI carries it). Run it when a change adds or removes a utility
# class, and commit the result with the change.
#
#   build/build-css.sh [path-to-tailwindcss-binary]
#
# The binary defaults to the one the Klyroo.UI build downloads (~/.klyroo/tailwind/4.3.5/), the version every Klyroo stylesheet is
# compiled with: building the documentation site or the playground of klyroo-stack fetches it. On another platform, pass the path
# of the tailwindcss v4.3.5 binary for it.
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
tw="${1:-$HOME/.klyroo/tailwind/4.3.5/tailwindcss-linux-x64}"
[[ -x "$tw" ]] || { echo "Tailwind binary not found: $tw" >&2; exit 1; }
input="$(mktemp --suffix=.css)"
trap 'rm -f "$input"' EXIT
cat > "$input" <<CSS
@layer theme, base, components, utilities;
@import 'tailwindcss/theme.css' layer(theme);
@import 'tailwindcss/utilities.css' layer(utilities) source(none);
@source '$here/src/Klyroo.Spreadsheet';
/* Written by hand, not generated: visually hidden text for the polite live region. */
[data-slot="spreadsheet-live"].sr-only{position:absolute;width:1px;height:1px;padding:0;margin:-1px;overflow:hidden;clip:rect(0,0,0,0);white-space:nowrap;border-width:0}
CSS
(cd "$here" && "$tw" -i "$input" -o src/Klyroo.Spreadsheet/wwwroot/klyroo-spreadsheet.css --minify)
