#!/usr/bin/env bash
# sopi-devkit Installer (Linux/macOS) — lädt das Release-ZIP für diese Plattform,
# prüft die SHA-256 gegen die Release-Prüfsummen und installiert nach
# ~/.local/share/devkit (überschreibbar). devkit aktualisiert sich später selbst
# über `devkit update` (ADR 0004).
#
#   curl -fsSL https://raw.githubusercontent.com/SoftwarePioniere/sopi-devkit/main/install.sh | bash
#   ./install.sh --version v0.1.1 --dir ~/tools/devkit
set -euo pipefail

REPO="SoftwarePioniere/sopi-devkit"
API="https://api.github.com/repos/$REPO"
DEFAULT_DIR="${XDG_DATA_HOME:-$HOME/.local/share}/devkit"
VERSION=""
DIR="$DEFAULT_DIR"
NO_PATH=0

usage() {
  cat <<'EOF'
devkit installieren (Linux/macOS)

  --version <tag>   Release-Tag (Default: neuestes Release, z. B. v0.1.0)
  --dir <pfad>      Zielverzeichnis (Default: ~/.local/share/devkit)
  --no-path         keinen Symlink in ~/.local/bin anlegen
  -h, --help        diese Hilfe
EOF
}

while [[ $# -gt 0 ]]; do
  case "$1" in
    --version) VERSION="${2:?--version braucht einen Tag}"; shift 2 ;;
    --dir)     DIR="${2:?--dir braucht einen Pfad}"; shift 2 ;;
    --no-path) NO_PATH=1; shift ;;
    -h|--help) usage; exit 0 ;;
    *) echo "Unbekannte Option: $1" >&2; usage >&2; exit 2 ;;
  esac
done

need() { command -v "$1" >/dev/null 2>&1 || { echo "Fehlt: $1" >&2; exit 1; }; }
need curl
need unzip

os="$(uname -s)"
arch="$(uname -m)"

case "$os" in
  Linux)  os_part="linux" ;;
  Darwin) os_part="osx" ;;
  *) echo "Nicht unterstütztes Betriebssystem: $os (nutze install.ps1 unter Windows)" >&2; exit 1 ;;
esac

case "$arch" in
  x86_64|amd64) arch_part="x64" ;;
  arm64|aarch64) arch_part="arm64" ;;
  *) echo "Nicht unterstützte Architektur: $arch" >&2; exit 1 ;;
esac

RID="$os_part-$arch_part"

if [[ -z "$VERSION" ]]; then
  VERSION="$(curl -fsSL "$API/releases/latest" | sed -n 's/^[[:space:]]*"tag_name":[[:space:]]*"\([^"]*\)".*/\1/p' | head -1)"
  [[ -n "$VERSION" ]] || { echo "Kein Release gefunden." >&2; exit 1; }
fi

ASSET="devkit-$RID-$VERSION.zip"
BASE="$API/releases/tags/$VERSION"

tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

echo "Plattform: $RID · Version: $VERSION"
echo "Lade $ASSET …"
curl -fsSL -o "$tmp/$ASSET" "https://github.com/$REPO/releases/download/$VERSION/$ASSET"

echo "Lade Prüfsummen …"
curl -fsSL -o "$tmp/SHA256SUMS.txt" "https://github.com/$REPO/releases/download/$VERSION/SHA256SUMS.txt"

expected="$(awk -v a="$ASSET" '$2 == "./" a { print $1 }' "$tmp/SHA256SUMS.txt")"
[[ -n "$expected" ]] || { echo "Keine Prüfsumme für $ASSET im Release." >&2; exit 1; }

if command -v sha256sum >/dev/null 2>&1; then
  actual="$(sha256sum "$tmp/$ASSET" | awk '{ print $1 }')"
else
  actual="$(shasum -a 256 "$tmp/$ASSET" | awk '{ print $1 }')"
fi

if [[ "$expected" != "$actual" ]]; then
  echo "SHA-256 stimmt nicht: erwartet $expected, erhalten $actual" >&2
  exit 1
fi
echo "SHA-256 ok"

unzip -q "$tmp/$ASSET" -d "$tmp/pkg"
[[ -f "$tmp/pkg/devkit" ]] || { echo "devkit im ZIP nicht gefunden." >&2; exit 1; }
chmod +x "$tmp/pkg/devkit" "$tmp/pkg/DevKit.Host" 2>/dev/null || true

mkdir -p "$(dirname "$DIR")"
rm -rf "$DIR.alt"
[[ -d "$DIR" ]] && mv "$DIR" "$DIR.alt"
mv "$tmp/pkg" "$DIR"
rm -rf "$DIR.alt"

if [[ "$NO_PATH" -eq 0 ]]; then
  bin_dir="$HOME/.local/bin"
  mkdir -p "$bin_dir"
  ln -sf "$DIR/devkit" "$bin_dir/devkit"
  echo "Symlink: $bin_dir/devkit"
  case ":$PATH:" in
    *":$bin_dir:"*) ;;
    *) echo "Hinweis: $bin_dir ist nicht im PATH — einmalig: export PATH=\"$bin_dir:\$PATH\"" ;;
  esac
fi

echo "Installiert unter $DIR"
"$DIR/devkit" version || true
echo
echo "Nächster Schritt: in ein Config-Repo wechseln (devkit.yaml) und 'devkit' starten."
