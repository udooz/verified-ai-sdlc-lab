#!/usr/bin/env bash
# Verified-build gate: proofs must pass and no escape hatch may appear in the spec.
set -euo pipefail
cd "$(dirname "$0")/.."

if grep -nE '\bassume\b|\{:axiom\}|\{:verify false\}' spec/Checkout.dfy; then
  echo "FAIL: escape hatch found in spec/Checkout.dfy (see AGENTS.md)"; exit 1
fi

dotnet dafny verify spec/Checkout.dfy
