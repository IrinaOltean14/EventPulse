# EventPulse admin micro-frontend

The admin app displays session capacity, near-capacity alerts, and a live user-events feed. It loads session data from the Gateway REST API and receives updates through SignalR.

It exposes `AdminApp` through Vite module federation for the shell. See the [root README](../../README.md) for the architecture, notification flow, and instructions for running the complete system.
