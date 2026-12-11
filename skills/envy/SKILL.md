---
name: envy
description: Environment variables and secrets on this Mac are managed by Envy. Use this whenever a task needs an environment variable, API key, token, password or connection string; when a command fails because one is missing; or before creating a .env file or adding an export to a shell startup file.
---

<!-- Written by Envy.app, which keeps it up to date. Remove it in Envy › Shell Integration › Coding agents; local changes are overwritten. -->

# Envy

This Mac manages environment variables and secrets with Envy, not with `.env` files or exports in `~/.zshrc`. Global variables load in every terminal; a project's variables load inside the folders linked to it. Secrets live in the macOS Keychain.

- Run `envy help` before working with environment variables, and use the `envy` command (`~/.config/envy/bin/envy` if it isn't on PATH).
- Missing variable: `envy status` shows what loads here, `envy list` what's defined. Secret values are never shown.
- Plain settings: `envy set NAME=value` goes to the project linked to this folder; add `--project NAME` or `--global` for another.
- Secrets: never ask the user to paste one into the chat, and never write one into a file. Run `envy add NAME --secret`: Envy opens for the user to paste it, so tell them it's waiting. For a new random value, such as a signing key or a local database password, add `--generate`: Envy makes one for the user to accept.
- Several secrets: run `envy add NAME --secret` for each, one after another. Envy shows the prompts one at a time, in that order, so tell the user how many are waiting. Each name shows up in `envy list PROJECT` once it's saved; one still missing after the user is done was cancelled.
- Found a `.env` file: offer `envy import FILE`, which moves its values into Envy without showing them.
- Your environment was fixed when you started. After a change, run commands as `envy exec -- <command>`.
- Never print secret values: no `echo` of secret variables, no unfiltered `env` or `printenv`, and don't read `~/.config/envy/vars.sh`.
- Ask the user before removing variables or switching anything off.
- If `envy` says a sandbox blocks it, run the same command again with permission to run outside the sandbox, or ask the user to run it.
