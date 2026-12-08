# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.0.0/)
and this project adheres to the following versioning pattern:

Given a version number MAJOR.MINOR.PATCH, increment:

- MAJOR version when the **API** version is incremented. This may include backwards incompatible changes;
- MINOR version when **breaking changes** are introduced OR **new functionalities** are added in a backwards compatible manner;
- PATCH version when backwards compatible bug **fixes** are implemented.

## [Unreleased]
### Changed
- signature verification tries the cached newest Stark public key, then fetches up to 10 keys once and tries each of them. Only the newest key is cached, so a key the API no longer lists is rejected
### Added
- PatchMulti method, the PATCH counterpart of Post, to update several resources in one request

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