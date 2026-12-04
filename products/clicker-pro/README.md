# Plug District Clicker Pro

A commercial Windows auto-clicker with a central license service and sales through both the Plug District website and Discord.

## Product layout

- `desktop/` — Windows client (planned: C# WPF/.NET 8)
- `license-api/` — Express API, PostgreSQL, Stripe webhook
- `discord/` — Plug District bot integration (planned)
- `website/` — storefront/customer portal integration (planned)

## First release scope

- Left/right mouse click, configurable interval/CPS, click count and hotkeys
- Start/stop and emergency stop
- Profiles stored locally
- Online license activation, validation, deactivation and admin revocation
- One active device per license by default
- Website checkout and Discord purchase flow through Stripe Checkout
- Webhook-verified fulfillment only; never trust client-side payment success or screenshots

## Security requirements

- Store only hashes of license keys and device fingerprints
- Keep Stripe and admin secrets on the server
- Verify Stripe webhook signatures against the raw request body
- Rate-limit activation and validation endpoints
- Do not ship admin credentials or API signing secrets in the desktop client
- Provide a documented offline grace policy only after online activation

## Local license API setup

1. Install Node.js 22+ and PostgreSQL.
2. Copy `.env.example` to `.env` and fill in secrets.
3. Create a PostgreSQL database and apply `schema.sql`.
4. Run `npm install`, then `npm run dev`.

See `license-api/README.md` for API details.
