# Prompt: fix an implementation from Dafny verifier output

Use with any coding agent. Paste the failing `.dfy` file and the verifier output below it.

---

You are implementing a method whose specification is fixed and signed off by the business.

**Rules (non-negotiable):**
- Do not change any `requires` or `ensures` clause, any `function` or `predicate`,
  or any `const`.
- Do not add `assume`, `{:axiom}` or `{:verify false}`.
- You may change the method body and add `assert`s, loop `invariant`s and lemmas.
- If you believe the specification is wrong, stop and explain why instead of editing it.

**Task:** Read the verifier output. For each error, identify the input that breaks the
named postcondition, explain the business bug in one sentence, then change the
implementation so the postcondition holds for every input. Return the complete file.

**Verifier output:**

```text
<paste `dotnet dafny verify <file> --extract-counterexample` output here>
```

**File:**

```dafny
<paste the file here>
```
