# Security Policy

## Supported versions

TazUO ships frequent releases. Security fixes go into the next release, so please make sure you are on the latest version before reporting.

| Version | Supported |
| --- | --- |
| Latest release | Yes |
| Older releases | No |

## Reporting a vulnerability

**Please don't report security issues in public GitHub issues, pull requests, discussions, or Discord.**

Report them privately through GitHub:

1. Go to the [Security tab](https://github.com/PlayTazUO/TazUO/security) of this repository.
2. Click **Report a vulnerability**.
3. Fill in the form.

Helpful details to include:

- the affected TazUO version and operating system
- what an attacker needs, for example running a game server, being on the network path, or getting the player to click something
- steps to reproduce, ideally with a harmless proof of concept
- the impact you observed
- a suggested fix, if you have one

## What to expect

- We aim to acknowledge reports within 7 days.
- We'll keep you updated while we work on a fix, and let you know when it ships.
- Please give us a reasonable amount of time to release a fix before sharing details publicly. 90 days from the report is the usual window, and we're happy to coordinate a disclosure date with you.
- With your permission, we'll credit you in the release notes.

## Scope

In scope:

- the TazUO client, including its packet handling, scripting, web map server, and other built-in features
- the build and release process in this repository

Out of scope:

- vulnerabilities in a game server, or in shard-specific modifications of TazUO
- issues that require an attacker who already has full control of the player's computer
