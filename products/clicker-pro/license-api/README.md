# Clicker Pro License API

Express + PostgreSQL service. Payment fulfillment is driven by verified Stripe webhooks, not browser redirects.

## Setup

```bash
npm install
cp .env.example .env
# Create the database, then:
psql "$DATABASE_URL" -f schema.sql
npm run dev
```

Never commit `.env`. Use HTTPS in production and set `DATABASE_SSL=true` when required by your database provider.

## Endpoints

- `GET /health` — service health
- `POST /v1/licenses/activate` — activate a key on one device
- `POST /v1/licenses/validate` — validate key + device binding
- `POST /v1/licenses/deactivate` — release the current device
- `POST /admin/licenses` — create a manual license (admin key required)
- `POST /admin/licenses/:id/revoke` — revoke a license (admin key required)
- `POST /webhooks/stripe` — verified Stripe checkout fulfillment

The API stores SHA-256 hashes of license keys and device fingerprints, not their raw values. The desktop client must generate a stable random installation ID and keep it in its app data directory; do not use invasive hardware fingerprinting.
