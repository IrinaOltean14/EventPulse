# EventPulse shell

The React shell provides the EventPulse sign-in experience and loads the attendee or admin micro-frontend based on the authenticated user's role.

The shell is built with Vite and React. In the container deployment, Nginx serves it at `/` and routes API and SignalR requests to the Gateway. See the [root README](../../README.md) for the architecture, startup instructions, and assessment mapping.
