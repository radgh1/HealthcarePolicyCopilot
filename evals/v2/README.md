# Evaluation V2 (synthetic, versioned)

This is a separately versioned, fictional-only evaluation fixture. The policy text is invented for software evaluation; it is not payer policy, patient data, clinical guidance, or a coverage recommendation. The version-1 files in `../` and all historical evaluation results remain unchanged.

`manifest.json` is the explicit document inventory. Every listed policy has a stable document ID, exact SHA-256, jurisdiction, plan type, effective date, and optional expiration date. The evaluator accepts only the registered `v2` set and paths beneath this directory. The evaluation clock is fixed in the manifest.

The three V1 sample documents are copied with only the two-character synthetic jurisdiction header `GA` replaced by `US`, preserving their body bytes and chunk offsets. All other documents are original synthetic fixtures.
