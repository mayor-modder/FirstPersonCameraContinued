# Follow button panel replacement

Private local version: `1.7.5-local-fixes`.

Switching selected vehicles can notify the mod before React replaces the entity-keyed actions panel. The immediate injection previously stopped all retries, so replacing the panel discarded Follow without recovery.

Keep the existing five-second retry window open, checking every 100 ms. An unchanged injected panel takes only a DOM lookup and identity check. When its panel changes or disappears, unmount and remove the old button before injecting into the replacement. Selection changes and component unmount still cancel both owned timers. No additional selection subscriptions are created.

The actual-TSX harness reproduced the bug for immediate and 250 ms delayed panel replacement before the repair. All seven UI tests pass after it, including removal of detached roots, duplicate prevention, timer expiry, deselection and unmount. The 23 C# tests, camera-return harness and terrain shader comparison passed. The complete local build passed with 124 existing warnings and no errors; focused private review found no actionable issue.

Gameplay verification remains pending: on the next launch, select one vehicle and then another directly several times. Each new panel should retain its Follow camera button; try it, exit, and clear selection. If it disappears, capture the two selected entities and the UI debugger state at `localhost:9444`.

This repair changes no terrain compatibility, journey tracking, camera-return behavior or saved settings. The existing fixes remain in the local fork. No changes are published.
