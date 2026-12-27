# Attribution and provenance

Original: Medkit Recovery / 急救包回血加成 [RE_Kenshi], by 长江大乔 (https://steamcommunity.com/profiles/76561199059276257). Original Workshop: https://steamcommunity.com/sharedfiles/filedetails/?id=3803536346.

Adapted by KaizOrenji for MeitouClient, with AI-assisted independent C# implementation of the documented behaviour. The archived original-reference `.mod` was byte-identical to the installed original Workshop item (SHA-256 BEAF1899448B219292DB589765A65771D1173203BDA93559EEF01085D91EDC76). The original distribution includes its root GNU GPL v3 LICENSE; the copy in this release is verbatim (SHA-256 230184F60BAE2FEAF244F10A8BAC053C8FF33A183BCC365B4D8B876D2B7F4809). No original native DLL, artwork or diagnostics are distributed. No public upstream source repository for this original has been verified; the included Source is the independently developed corresponding C# source of this port, not a copy of the native code. Original source licence notices and attribution preserved. Port supplied under GNU GPL v3. Adaptation and packaging reviewed/updated 27 December 2026; original file left unchanged.

Release assembly compiled for 0.53.0 without debug path records; SHA-256 1CBB35E6FA0454C9A8CAC61942E01720F6EE2B710813F8F000FB01DDA256DBAC. 113/113 CPU fixture checks passed with the exact distributable assembly using official Meitou 0.53.0 libraries: actual Harmony loader, wound recovery and medical save round-trip. No full campaign or graphics test. The earlier 0.25 edition remains separate. This is a beta release; the exact version is pinned in the manifest.


Publication packaging on 27 December 2026: fresh FCS header authored by KaizOrenji, unique filename MedkitRecovery-Meitou.mod, own description, no original editor merge metadata or Workshop ID. The 0 data records compare equal after write/read; dependency/reference lists retained unchanged. Original-reference SHA-256 BEAF1899448B219292DB589765A65771D1173203BDA93559EEF01085D91EDC76; new FCS SHA-256 A07F1AE67BB8B5A85EB503ACD3B7DBE613833E6B4DF8778526F68982C9643F04. Actual named package re-tested successfully against official Meitou 0.53.0. Original source/data/license credits kept; no old Workshop metadata copied.

Publication header updated to add the complete Workshop description, no native records or references changed. Updated FCS SHA-256: A07F1AE67BB8B5A85EB503ACD3B7DBE613833E6B4DF8778526F68982C9643F04.

0.1.1: corrected global healing multiplier in off-screen recovery and clarified patient-level semantics. See CHANGELOG.md for the regression evidence and test scope.
