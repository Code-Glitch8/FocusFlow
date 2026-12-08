# FocusFlow Chrome Extension

This directory contains the installable Chrome Extension package for FocusFlow.

## Install

1. Download and extract `FocusFlow-Chrome-Extension.zip`.
2. Open `chrome://extensions` in Chrome.
3. Enable **Developer mode**.
4. Choose **Load unpacked** and select the extracted extension directory.

## Google sign-in configuration

Before Google sign-in can work, configure the Firebase Web API key, Firebase project ID, and Chrome Extension OAuth client ID in the extension configuration, then enable Google as a sign-in provider in Firebase Authentication. The package currently contains placeholders for those project-specific values; sign-in cannot be verified until they are replaced.

See the repository-root `CHROME_EXTENSION_SETUP.md` for the setup details.
