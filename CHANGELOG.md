# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/)
and this project adheres to the following versioning pattern:

Given a version number MAJOR.MINOR.PATCH, increment:

- MAJOR version when the **API** version is incremented. This may include backwards incompatible changes;
- MINOR version when **breaking changes** are introduced OR **new functionalities** are added in a backwards compatible manner;
- PATCH version when backwards compatible bug **fixes** are implemented.

## [Unreleased]

## [0.5.0] - 2026-12-18
### Changed
- starkbank-ecdsa to v2.0.0

## [0.4.0] - 2026-12-16
### Changed
- signature verification tries the cached Stark public key first and, when it does not match, fetches up to 10 keys once and tries each of them. Only the first usable key is cached, so a key the API no longer lists is rejected once the list is fetched
### Added
- PatchMulti method, the PATCH counterpart of Post, to update several resources in one request
### Fixed
- Stark public key the library cannot read or that is not secp256k1 is skipped instead of failing the verification, and is never cached
- empty list or list without a usable Stark public key clears the cached key, while transport and contract errors keep it
- public key response that is not JSON or has no publicKeys list raises UnknownError
- Parse.VerifySignature with refresh or an empty cache requested the public key with the API and SDK versions swapped, which failed with UnknownError; it now verifies against every listed key
- only library parse errors become InvalidSignatureError when the signature is parsed
- 400 response whose errors is not a list of objects raises UnknownError, and no error message created for it carries the response body. On master `{}` and `"errors": null` raised NullReferenceException, `"errors": "x"` and `"errors": 5` raised ArgumentException, and a non-empty object or a list of non-objects raised RuntimeBinderException. `{"errors": {}}` used to produce an InputErrors with no errors and now raises UnknownError, so a caller that caught InputErrors for it must also handle UnknownError
- the public Parse.GetPublicKeyPem requests limit=10 (was 1), skips keys the library cannot read or that are not secp256k1, caches the first usable key and clears the cached key when none is usable, in which case it raises InvalidOperationException; the library's parse error for an unreadable PEM no longer escapes, and list items without a string content are skipped

## [0.3.0] - 2026-10-15
### Added
- plural of resource names ending in "ch", "sh" or "x", which now take "es" (speech becomes speeches)
- Dictionary<string, object> and Dictionary<string, string> properties printed as type names in SubResource.ToString

## [0.2.0] - 2026-03-03
### Added
- Put method

## [0.1.1] - 2025-04-22
### Fixed
- PostSubResource method

## [0.1.0] - 2024-07-01
### Added
- restRaw methods
- restRaw tests

## [0.0.9] - 2024-01-05
### Added
- basic functionalities for StarkBank and StarkInfra SDKs