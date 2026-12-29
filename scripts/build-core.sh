#!/usr/bin/env bash
# Spec → proof → C#. Run after any change to spec/Checkout.dfy.
set -euo pipefail
cd "$(dirname "$0")/.."

./scripts/verify.sh
dotnet dafny translate cs spec/Checkout.dfy \
  --output backend/Checkout.Verified/Generated/CheckoutCore.cs
rm -f backend/Checkout.Verified/Generated/*.dtr
dotnet build backend/Checkout.slnx
