# LUBA Service Lab v0.40.3

## Error timeline
- X-axis labels are now always two-line: full local date above, exact local time below.
- Tick count adapts to available chart width to reduce label overlap.
- Event/cluster hover details use an explicitly opened WPF `Popup`, fixing cases where assigning `ToolTip` during `MouseMove` highlighted the point but never showed a window.
- Hover popup shows error name, exact date/time, code, node and severity; clustered points list their contained events.

## Mammotion Service authentication
- Mammotion Service authentication is shared between robot workspaces in the same application process.
- A new workspace can adopt the active service token/session instead of behaving like a fresh unauthenticated application.
- HTTP/body authentication failures invalidate the stale access token, perform one fresh login with the known service credentials and retry the request once.
- A repeated authentication failure is shown as `ТРЕБУЕТСЯ АВТОРИЗАЦИЯ MAMMOTION` instead of exposing the raw aftersale endpoint/server authentication text.
- Detailed server errors remain in the safe diagnostic log.
- The remote robot window preserves and labels the most recent successfully retrieved profile as cached/stale when authorization is unavailable.
