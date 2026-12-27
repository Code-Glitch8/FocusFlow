# FocusFlow voice-assistant handoff

## Android handoff currently included

FocusFlow accepts this URI:

`focusflow://start?plan=<URL-encoded natural-language study plan>`

Example (URL-encode the plan value):

`focusflow://start?plan=Chemistry%20Chemical%20Bonding%20and%2025%20PYQs%20for%2090%20minutes`

It opens the existing voice-focus review screen with the plan prefilled. The user reviews the parsed tasks and confirms the session; an external app cannot silently start or modify a session.

## Gemini support boundary

A custom Gemini-to-Android app action is not enabled merely by adding a deep link. Google's current Android AppFunctions documentation says AppFunctions run on Android 16+ and Gemini access requires the Connected Apps Platform developer preview and submission in Google Connected Console. The realme Narzo 90x software currently targeted by this project must be checked for Android 16 support before AppFunctions can be used. Until the app is accepted in Google's preview and the device supports the feature, the deep-link handoff is the supported fallback.

Do not claim hands-free Gemini invocation is available until it is tested with a registered FocusFlow AppFunction on a supported device.
