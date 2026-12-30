# Local builds and coding agents

## Goal

Show work in progress, requests for attention and outcomes in the same inbox on every enabled screen. Integrations are optional. A build, test run or agent continues even when Island is closed, busy or incompatible.

Implement a deterministic synthetic source first, then a local reporter, then opt-in coding-tool adapters. The names and CLI commands below describe the **proposed implementation**. The receiver, `island report` and the Claude Code hook command exist. See [STATUS.md](STATUS.md) for what has been tested.

## 1. Status transport

Use a local Windows named pipe scoped to the signed-in user and interactive session, with a versioned endpoint. Example name pattern is `Island.Status.v1.<sessionId>.<localUserKey>`. Derive both suffixes locally. A pipe name is public information, never an authentication secret.

- Start the receiver only if a local source is enabled. Use explicit local-client restrictions and the access controls in [SECURITY.md](SECURITY.md).
- One connection carries one frame and one reply. A frame consists of a 4-byte unsigned little-endian payload length followed by exactly that many UTF-8 JSON bytes. Use the same framing for the reply. No BOM. Maximum request 8192 bytes, reply 512 bytes.
- Reject zero, oversize, malformed, duplicate-key or deeply nested JSON before calling the reducer. Set a short deadline for reading the frame. Reserve a bounded buffer only after the length check.
- Begin with eight concurrent clients, an ingress queue of 256 messages and a one-second server deadline per request. Keep publisher effort under 300 ms for hooks. If no receiver is available, exit the reporter quietly. Never hold an agent waiting for Island.
- The acknowledgement reflects an accepted state transition or a known duplicate. It does not promise the user saw a banner. No commands or control decisions travel back.

### Example request

```json
{
  "version": 1,
  "eventId": "cd01cf3f-46e2-4213-af07-535370bbf05a",
  "runId": "a40b56a4-c69f-48ef-934d-2121b5e56784",
  "sequence": 2,
  "source": "buildCli",
  "project": "web",
  "activity": "test",
  "state": "failed",
  "occurredAt": "2026-12-30T09:00:09Z",
  "exitCode": 1
}
```

### Example reply

```json
{
  "version": 1,
  "eventId": "cd01cf3f-46e2-4213-af07-535370bbf05a",
  "result": "accepted"
}
```

| Field | Validation |
|---|---|
| `version` | Integer 1. Reject other contracts with `unsupportedVersion`. |
| `eventId` | New UUID for a distinct update. Reuse it on an identical retry. |
| `runId` | UUID for one command execution or agent turn. Use a new ID for a retry of the underlying job. |
| `sequence` | Positive integer, increasing within a run. Gaps are allowed. An earlier or repeated value cannot overwrite newer state. |
| `source` | `buildCli`, `codex` or `claudeCode`. Must be enabled. Synthetic events bypass the pipe and use a test-only source. |
| `project` | A short user-chosen alias matching `^[a-zA-Z0-9_-]{1,32}$`. Never derive this field from a path or private repository name without user choice. |
| `activity` | `build` or `test` for the CLI. `agentTurn` for agents. |
| `state` | `running`, `waiting`, `succeeded`, `failed`, `finished` or `cancelled`. The reducer derives `stale` locally. |
| `occurredAt` | RFC 3339 UTC time with Z suffix. Allow at most 30 seconds into the future. Events older than five minutes are rejected. |
| `exitCode` | An integer required for terminal build/test success or failure. Zero is success and nonzero is failure. Omit for other states. |
| `progress` | Optional integer 0-100 for running build/test work if the producer has measured it. |

Reject unknown fields and input other than a flat object of these scalar values. Reject all raw strings for descriptions, commands, window handles, file paths, URLs or agent messages. Build the display text inside the app. Source is a label supplied by a local producer, not proof of which program generated the event.

## 2. Task reducer

Use `(source, runId)` as the subject key. Pin the original project and activity to each run. Store the highest accepted sequence and last observed time. Keep the newest 2,048 event IDs for up to ten minutes and bounded terminal records for at least the accepted retry horizon while the process is alive. If the terminal cache is full before expiry, reject excess new runs as busy instead of silently forgetting recent terminal states.

| Existing state | Incoming update | Outcome |
|---|---|---|
| Missing | Valid running, waiting or terminal result | Create the run, allowing a completion-only producer. |
| Active | Higher sequence, same activity and project | Update state. A repeated waiting status creates no new alert until the run leaves waiting. |
| Active | No update for 15 minutes | Show “Status unknown”. A later valid higher sequence can resume or finish the task. |
| Terminal | Any further update with the same run ID | Preserve terminal result. A new invocation needs a new run ID. |
| Any | Previously seen event ID | Return `duplicate` without another transition. |
| Any | Old or conflicting sequence | Return `ignored`. Do not rewind the task. |

A request for attention is withdrawn, or dropped from the queue, as soon as its run stops waiting. A later wait is a new request.

A terminal agent turn may be `finished`, `failed` or `cancelled` based on the underlying tool’s event. Only an explicit successful build/test exit produces `succeeded`. A finished AI response says nothing about the correctness of proposed code.

A bounded V1 store can keep 64 active jobs, 512 recent terminal state markers and the most recent 50 visible outcomes. Keep active jobs outside the visible-history cap. Marking read or dismissing a row updates every display at once. Coalesce progress for rendering. Status events older than five seconds can update the inbox but do not interrupt the user. Use receipt time from a monotonic clock for queue expiry.

Valid reply results are `accepted`, `duplicate`, `ignored`, `invalid`, `disabled`, `unsupportedVersion` and `busy`. For invalid frames lacking an ID, omit the ID or close the connection. Log only the result and a local counter.

## 3. How the source screen is chosen

When an integration can establish an originating window from a verified local process relationship or user-approved window mapping, store its identity outside the payload. Re-check process creation time, owner session and HWND before using it. If the process exits, discard the binding. Windows Terminal tabs can share a window, so no adapter should promise it can target a specific tab without a documented API.

An unbound sender follows the foreground, cursor and primary fallback rules in [MULTI_MONITOR.md](MULTI_MONITOR.md). If resolving a source is ambiguous, disable the Open source action. Incoming events cannot launch apps or request focus.

## 4. Proposed developer commands

Implement `island report` as a typed command. Generate timestamps and event IDs in the CLI. Each invocation reports a single status to an existing desktop process. It does not launch work for the caller. Provide `--help` and a dry-run mode that shows only validated fields.

```powershell
# Intended use after the CLI is implemented and installed.
$runId = [guid]::NewGuid().ToString()
island report --run $runId --sequence 1 --project web --activity build --state running
npm run build
$buildExit = $LASTEXITCODE
$state = if ($buildExit -eq 0) { "succeeded" } else { "failed" }
island report --run $runId --sequence 2 --project web --activity build --state $state --exit-code $buildExit
exit $buildExit
```

Use this inside a dedicated wrapper script. In a production wrapper, first check for the reporter with `Get-Command`, handle missing tools and reporter exceptions, and ensure both reporting calls are best effort. Preserve the original command’s exit code even if the second report fails. Never pipe build output to the island. For Laravel, wrap `php artisan test` with activity `test` using a new run ID. For a long-running server, report ready only from a confirmed readiness signal.

## 5. Coding-tool adapters

| Provider | Proposed event mapping | Guardrail |
|---|---|---|
| Codex | `UserPromptSubmit` starts a turn. `PermissionRequest` may set waiting. A supported later tool event can restore running. `Stop` can close that turn as finished. | Verify the installed host and hook version. Review trust in the tool. Never return approval JSON. |
| Claude Code | `UserPromptSubmit` starts a turn. A `permission_prompt` or `elicitation_dialog` notification sets waiting, and `PostToolUse` restores running. `Stop` finishes, `StopFailure` fails, and `Interrupt` or `SessionEnd` cancels. Idle notifications are ignored because they follow a finished turn. | Keep subagent completion distinct. Never treat `SubagentStop` as a completed main turn. |
| Antigravity or another tool | Add a provider only after confirming the documented event surface for that version. | Offer generic CLI reporting while native support is unavailable. No polling private transcript files. |

A session can contain many turns. A separate **adapter layer** must correlate provider session and turn identifiers to locally generated run IDs and monotonically increasing sequence numbers. Use a single serialised per-session broker inside the desktop process for this mapping. A short-lived hook can pass a bounded opaque correlation key and enum through a separate restricted adapter channel. Do not add provider keys to the public status payload.

The adapter channel uses the same framing, limits and access rules on a second pipe, `Island.Agent.v1.<sessionId>.<localUserKey>`, which runs only while an agent source is enabled:

| Field | Validation |
|---|---|
| `version` | Integer 1. |
| `provider` | `codex` or `claudeCode`. |
| `session` | 32 lowercase hex characters: a truncated SHA-256 of the tool's session ID. |
| `turn` | Optional, same format, from the tool's turn or prompt ID. |
| `event` | `started`, `waiting`, `resumed`, `finished`, `failed`, `cancelled` or `sessionEnded`. |

Replies use the format above without an `eventId`. The project alias of an agent turn is always the tool's name.

Define and test that secondary contract before implementing hooks. Only accept an allowlisted provider, opaque local session key, optional turn key and a lifecycle enum. No raw prompt or tool parameters. If a reliable unique turn key is unavailable and two active turns overlap, mark status uncertain and suppress completion. Never guess the project. Remember every identified turn that has closed, however it closed, for ten minutes and at most 2,048 turns, so a late event cannot reopen it.

### Connection lifecycle

1. Detect support from explicit user selection and a version check. Show exactly which event types and files would change.
2. Preview the minimal change. Preserve unrelated hooks and existing settings. Register only after the user opts in. Skip duplicate registrations.
3. Parse only the necessary allowlisted fields from hook input in memory. Discard the rest without logging. A notification hook has no security or approval authority. Return to the tool without an instruction or decision, even on timeout.
4. Test start, waiting and completion in a harmless project. Confirm the tool still runs normally with Island closed and the receiver denied.
5. Disconnect removes only records created by Island. Preserve user edits and provide a manual diff if the configuration changed externally.

`island claude` previews the change to the user's Claude Code `settings.json`, `--connect` applies it and `--disconnect` removes only entries whose command is `island.exe hook claude`. The previous file is kept as `settings.json.island-backup`. A file with comments or an unexpected shape is left unchanged.

**Connect** on the card and in Settings does the same with one click. That click is the opt-in, for the hooks and for receiving the status. Island looks in `.claude`, in other `.claude-*` folders of the user that Claude Code has used, and in the folder named by `CLAUDE_CONFIG_DIR`, at most eight. It changes all of them, writes each file in one step and only if nobody changed it meanwhile, and names those it had to leave alone. **Disconnect** in Settings takes the entries out of all of them. Island reads these files when it starts and when Settings opens, only to know whether its own entries are there, and keeps nothing from them.

The live provider documentation and implementation checkpoints are indexed in [REFERENCES.md](REFERENCES.md). Keep a tested-version matrix in the release notes as adapters become available.
