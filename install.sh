#!/bin/sh
# Installs GedFire for the current user from its GitHub release. Needs no .NET.
#
#   curl -fsSL https://raw.githubusercontent.com/morrillonline/GedFire/main/install.sh | sh
#
# Run it again to update. Optional environment variables:
#   GEDFIRE_VERSION          a release to install, such as 4.2.13 (default: the latest)
#   GEDFIRE_INSTALL_DIR      where gedfire goes (default: ~/.local/bin)
#   GEDFIRE_NO_MODIFY_PATH   set to 1 to leave the shell profile alone

set -eu

releases="https://github.com/morrillonline/GedFire/releases"

fail() {
    echo "gedfire install: $1" >&2
    exit 1
}

have() {
    command -v "$1" >/dev/null 2>&1
}

# The release archive for this machine, such as GedFire-linux-x64.
archive_name() {
    case "$(uname -m)" in
        x86_64 | amd64) arch=x64 ;;
        arm64 | aarch64) arch=arm64 ;;
        *) fail "no release is built for $(uname -m). With the .NET 10 SDK, use: dotnet tool install --global GedFire" ;;
    esac
    case "$(uname -s)" in
        Darwin) os=osx ;;
        Linux)
            os=linux
            if [ "$arch" != x64 ] || (ldd --version 2>&1 || true) | grep -qi musl; then
                fail "the Linux release is built for x64 with glibc. With the .NET 10 SDK, use: dotnet tool install --global GedFire"
            fi
            ;;
        *) fail "no release is built for $(uname -s). On Windows, use install.ps1." ;;
    esac
    echo "GedFire-$os-$arch"
}

download_url() {
    version="${GEDFIRE_VERSION:-}"
    version="${version#v}"
    if [ -n "$version" ]; then
        echo "$releases/download/v$version/$1.zip"
    else
        echo "$releases/latest/download/$1.zip"
    fi
}

download() {
    if have curl; then
        curl -fsSL -o "$2" "$1"
    elif have wget; then
        wget -q -O "$2" "$1"
    else
        fail "curl or wget is needed to download the release."
    fi
}

extract() {
    if have unzip; then
        unzip -q "$1" -d "$2"
    elif have python3; then
        python3 -m zipfile -e "$1" "$2"
    else
        fail "unzip is needed to open the release archive."
    fi
}

# The file a new shell reads, by the user's login shell; empty when the user must add the directory themselves.
shell_profile() {
    case "$(basename "${SHELL:-sh}")" in
        zsh) echo "${ZDOTDIR:-$HOME}/.zshrc" ;;
        bash)
            if [ "$(uname -s)" = Darwin ]; then echo "$HOME/.bash_profile"; else echo "$HOME/.bashrc"; fi
            ;;
        fish) echo "" ;;
        *) echo "$HOME/.profile" ;;
    esac
}

add_to_path() {
    case ":$PATH:" in
        *":$1:"*) return ;;
    esac
    line="export PATH=\"$1:\$PATH\""
    profile="$(shell_profile)"
    if [ "${GEDFIRE_NO_MODIFY_PATH:-}" = 1 ] || [ -z "$profile" ]; then
        echo "$1 is not on your PATH. Add it to run gedfire by name."
        return
    fi
    if ! grep -qsF "$line" "$profile"; then
        printf '\n# Added by the GedFire installer\n%s\n' "$line" >> "$profile"
        echo "Added $1 to your PATH in $profile."
    fi
    echo "Open a new terminal, or run: $line"
}

main() {
    archive="$(archive_name)"
    url="$(download_url "$archive")"
    install_dir="${GEDFIRE_INSTALL_DIR:-$HOME/.local/bin}"
    target="$install_dir/gedfire"

    work="$(mktemp -d 2>/dev/null || mktemp -d -t gedfire-install)"
    trap 'rm -rf "$work"' EXIT

    echo "Downloading $url"
    download "$url" "$work/$archive.zip" || fail "could not download $url"
    extract "$work/$archive.zip" "$work"
    [ -f "$work/$archive/GedFire" ] || fail "the release archive holds no $archive/GedFire."

    # Copied beside the target, then renamed over it: a gedfire that is running keeps its old file until it restarts.
    mkdir -p "$install_dir"
    cp "$work/$archive/GedFire" "$target.new"
    chmod 755 "$target.new"
    mv -f "$target.new" "$target"

    installed="$("$target" --version)" || fail "gedfire was installed to $target but did not run."
    echo "Installed $installed to $target"
    add_to_path "$install_dir"
    echo "Run \"gedfire help\" to get started. An MCP client can launch it as $target"
}

main "$@"
