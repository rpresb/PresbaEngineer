# PresbaEngineer v0.0.1

First public testing release of the PresbaEngineer LMU overlay.

## Highlights

- Live WPF overlay for speed, RPM, gear, pedals, and setup state.
- Player detection and visibility behavior tuned for LMU shared memory.
- Driver/objective panel with expected position and pass targets.
- Recommendation engine updates for brake bias, TC, and ABS suggestions.
- Initial UX refinements for overlay layout and debug session visibility.

## Included Artifact

- `PresbaEngineer.Overlay-v0.0.1-win-x64.zip`
  - Framework-dependent Windows x64 build.
  - Launch with `PresbaEngineer.Overlay.exe`.

## Runtime Requirement

- Install .NET 8 Desktop Runtime on the target machine.

## Notes For Testers

- Start Le Mans Ultimate first, then start the overlay.
- If SmartScreen appears, choose **More info** then **Run anyway**.
- Telemetry source priority is shared memory first, then fallback sources.

## Known Constraints

- Overlay build artifacts can be file-locked while the app is running; close the app before rebuilding.
- This is an early test build focused on validation and feedback.
