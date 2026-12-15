# ClubFlow monitoring and demo

## Start local monitoring

Start Docker Desktop. In the backend terminal, configure the same demo password and optional Gemini key as in the [setup guide](../README.md), then run the API on a port that Docker Desktop can reach:

```powershell
dotnet run --project src/ClubFlow.Api -- --urls http://0.0.0.0:5024
```

Start monitoring from the repository root:

```powershell
docker compose -f monitoring/compose.yml up -d
```

| Surface | Local link | What to check |
| --- | --- | --- |
| Grafana | [ClubFlow monitoring](http://localhost:3000/d/clubflow-overview) | All three series load and display their thresholds. |
| Prometheus | [Scrape targets](http://localhost:9090/targets) and [alert rules](http://localhost:9090/alerts) | The `clubflow` target is up. All three alert rules are listed. |
| Alertmanager | [Active alerts](http://localhost:9093) | Firing alerts route to the configured receiver. |

The base file starts local monitoring. Apply the Telegram override to enable channel delivery. Five-second scrape and evaluation intervals let the demo show changes shortly after requests complete. Wait for at least two successful scrapes before triggering an alert.

## Configure Telegram delivery

1. In Telegram, use BotFather to create a dedicated bot. Add it to the team channel as an administrator with permission to post messages. Post a regular message in that channel so the bot receives a channel update. [Telegram bot setup](https://core.telegram.org/bots/tutorial)
2. From the repository root, run this in PowerShell 7. It displays channel titles and numeric IDs from the bot's pending updates. Use the ID for the team channel. [Telegram Bot API](https://core.telegram.org/bots/api#getupdates)

   ```powershell
   $botToken = Read-Host 'Telegram bot token' -MaskInput
   $updates = Invoke-RestMethod -SkipHttpErrorCheck "https://api.telegram.org/bot$botToken/getUpdates"
   if (!$updates.ok) { throw 'Telegram rejected the bot update request.' }
   $updates.result |
     ForEach-Object { $_.channel_post.chat } |
     Where-Object { $_ } |
     Select-Object title, id -Unique
   $channelId = Read-Host 'Numeric ID of the team channel'
   if ($channelId -notmatch '^-[0-9]+$') { throw 'Enter the negative numeric ID of the Telegram channel.' }
   New-Item -ItemType Directory -Path monitoring/.local -Force | Out-Null
   Set-Content -LiteralPath monitoring/.local/telegram-token -Value $botToken -NoNewline
   Set-Content -LiteralPath monitoring/.local/telegram-chat-id -Value $channelId -NoNewline
   Remove-Variable botToken
   ```

3. Start the stack with the Telegram override. The two files under `monitoring/.local/` are ignored by Git and mounted as secrets for Alertmanager.

   ```powershell
   docker compose -f monitoring/compose.yml -f monitoring/compose.telegram.yml up -d
   ```

4. Trigger the full-event alert below. Confirm the Telegram channel received the indicator, observed value, and threshold. If it has already fired, let it clear below the threshold and wait at least 30 seconds for Alertmanager to process the cleared group before rehearsing another firing.

## Metrics and response

| Category | Indicator and threshold | Why this threshold | Response |
| --- | --- | --- | --- |
| System | API 5xx rate above 5% with at least 20 requests in 5 minutes | The request minimum keeps isolated failures during low traffic from paging the team. | Check API logs for the failing route and recent changes. Verify the 5xx rate drops after the fix. |
| Business | At least 3 full-capacity registration rejections in 2 minutes | Repeated rejected registrations signal demand or capacity worth investigating. | Identify which event is full, compare its active registrations with capacity, and decide whether to add seats or offer another session. |
| AI | At least 3 checklist fallbacks in 5 minutes | Repeated failures indicate the provider, its quota, or output validation needs attention. | Check backend logs, provider status, credential or quota availability, and response shape. Keep manual editing available while investigating. |

The dashboard and alert rules use anchored Prometheus counter increases so the observed count reflects sampled changes without extrapolating beyond them. [Prometheus range selectors](https://prometheus.io/docs/prometheus/latest/querying/basics/#extended-range-selectors)

## Walk through the four use cases

Before the presentation clock starts, sign in as the organizer and attendee in separate browser profiles. Open ClubFlow, Grafana, Prometheus Alerts, and the Telegram channel in advance. Check that the seeded Robotics Lab is still upcoming and full so it can trigger the capacity alert.

1. **Publish as an organizer.** In an organizer browser profile sign in, create a draft, and publish it. Show the field error for an end before the start. Fix it, save the draft, and publish. Confirm the event appears in the attendee profile.
2. **Reserve a seat.** As `attendee2@example.test`, open the published event and reserve a seat. Open **My registrations** to show the active reservation.
3. **Cancel a registration.** Cancel and confirm. Show the cancelled entry and the seat available again on the event.
4. **Generate and approve a checklist.** With Gemini configured, generate a draft, apply its suggestions to the editor, and enter a revision instruction. Review, apply, and edit the revision, then approve and save. Open the event again to show the saved tasks. Demonstrate manual editing if the provider is unavailable.

For the **live alert**, use the attendee profile to open **Hands-on Robotics Lab**, which has a single seat reserved by the other attendee on a fresh demo database. Click **Reserve a seat** three times, waiting for each full-event response. Allow the next scrape and rule evaluation to finish, show the alert firing in Prometheus, and show the actual channel message. Use the runbook response above to explain what the organizer would check. Rehearse the delivery timing and run the six-case AI evaluation before the presentation.

## Verify configuration

```powershell
promtool check config monitoring/prometheus.yml
promtool test rules monitoring/clubflow.rules.test.yml
amtool check-config monitoring/alertmanager.yml monitoring/alertmanager.telegram.yml
```
