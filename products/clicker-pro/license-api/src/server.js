require("dotenv").config();

const crypto = require("node:crypto");
const express = require("express");
const helmet = require("helmet");
const rateLimit = require("express-rate-limit");
const { Pool } = require("pg");
const Stripe = require("stripe");

const required = ["DATABASE_URL", "ADMIN_API_KEY", "STRIPE_SECRET_KEY", "STRIPE_WEBHOOK_SECRET"];
for (const name of required) {
  if (!process.env[name]) throw new Error(`Missing required environment variable: ${name}`);
}

const app = express();
const pool = new Pool({
  connectionString: process.env.DATABASE_URL,
  ssl: process.env.DATABASE_SSL === "true" ? { rejectUnauthorized: true } : false
});
const stripe = new Stripe(process.env.STRIPE_SECRET_KEY);

app.disable("x-powered-by");
app.use(helmet());

const apiLimiter = rateLimit({ windowMs: 60_000, limit: 40, standardHeaders: "draft-7", legacyHeaders: false });
const adminLimiter = rateLimit({ windowMs: 60_000, limit: 20, standardHeaders: "draft-7", legacyHeaders: false });

function sha256(value) {
  return crypto.createHash("sha256").update(value, "utf8").digest("hex");
}
function newLicenseKey() {
  const raw = crypto.randomBytes(24).toString("base64url").toUpperCase();
  return `PDCP-${raw.match(/.{1,6}/g).join("-")}`;
}
function validDevice(value) {
  return typeof value === "string" && value.length >= 16 && value.length <= 128;
}
function adminOnly(req, res, next) {
  const supplied = req.get("x-admin-key") || "";
  const expected = process.env.ADMIN_API_KEY;
  const a = Buffer.from(supplied);
  const b = Buffer.from(expected);
  if (a.length !== b.length || !crypto.timingSafeEqual(a, b)) {
    return res.status(401).json({ error: "unauthorized" });
  }
  next();
}

app.get("/health", (_req, res) => res.json({ ok: true, service: "plug-district-clicker-pro-license-api" }));

// Stripe requires the raw request body for signature verification.
app.post("/webhooks/stripe", express.raw({ type: "application/json" }), async (req, res) => {
  let event;
  try {
    event = stripe.webhooks.constructEvent(req.body, req.get("stripe-signature"), process.env.STRIPE_WEBHOOK_SECRET);
  } catch {
    return res.status(400).send("Invalid webhook signature");
  }

  const client = await pool.connect();
  try {
    await client.query("BEGIN");
    const inserted = await client.query(
      "INSERT INTO stripe_events(event_id) VALUES($1) ON CONFLICT DO NOTHING RETURNING event_id",
      [event.id]
    );
    if (inserted.rowCount === 0) {
      await client.query("COMMIT");
      return res.json({ received: true, duplicate: true });
    }

    if (event.type === "checkout.session.completed") {
      const session = event.data.object;
      if (session.payment_status === "paid") {
        const plan = session.metadata?.plan;
        if (!["monthly", "lifetime"].includes(plan)) throw new Error("Unknown or missing plan metadata");
        const key = newLicenseKey();
        const expiresAt = plan === "monthly" ? new Date(Date.now() + 30 * 24 * 60 * 60 * 1000) : null;
        await client.query(
          `INSERT INTO licenses(key_hash, plan, customer_email, discord_user_id, stripe_session_id, expires_at)
           VALUES($1, $2, $3, $4, $5, $6)`,
          [sha256(key), plan, session.customer_details?.email || null, session.metadata?.discord_user_id || null, session.id, expiresAt]
        );
        // Key delivery is intentionally delegated to the authenticated website/Discord fulfillment worker.
        // Do not log or return license keys from this public webhook endpoint.
      }
    }

    await client.query("COMMIT");
    return res.json({ received: true });
  } catch (error) {
    await client.query("ROLLBACK");
    console.error("Stripe webhook processing failed:", error.message);
    return res.status(500).send("Webhook processing failed");
  } finally {
    client.release();
  }
});

app.use(express.json({ limit: "32kb" }));
app.use("/v1", apiLimiter);

app.post("/v1/licenses/activate", async (req, res) => {
  const { key, deviceId } = req.body || {};
  if (typeof key !== "string" || key.length > 100 || !validDevice(deviceId)) {
    return res.status(400).json({ error: "invalid_request" });
  }
  const client = await pool.connect();
  try {
    await client.query("BEGIN");
    const found = await client.query(
      "SELECT * FROM licenses WHERE key_hash = $1 FOR UPDATE",
      [sha256(key.trim().toUpperCase())]
    );
    const license = found.rows[0];
    if (!license || license.status !== "active" || (license.expires_at && new Date(license.expires_at) <= new Date())) {
      await client.query("ROLLBACK");
      return res.status(403).json({ error: "license_invalid_or_expired" });
    }
    const deviceHash = sha256(deviceId);
    const existing = await client.query(
      "SELECT id FROM license_activations WHERE license_id=$1 AND device_hash=$2 AND deactivated_at IS NULL",
      [license.id, deviceHash]
    );
    if (existing.rowCount === 0) {
      const active = await client.query(
        "SELECT COUNT(*)::int AS count FROM license_activations WHERE license_id=$1 AND deactivated_at IS NULL",
        [license.id]
      );
      if (active.rows[0].count >= 1) {
        await client.query("ROLLBACK");
        return res.status(409).json({ error: "device_limit_reached" });
      }
      await client.query(
        "INSERT INTO license_activations(license_id, device_hash) VALUES($1, $2)",
        [license.id, deviceHash]
      );
    } else {
      await client.query(
        "UPDATE license_activations SET last_seen_at=NOW() WHERE license_id=$1 AND device_hash=$2 AND deactivated_at IS NULL",
        [license.id, deviceHash]
      );
    }
    await client.query("COMMIT");
    return res.json({ activated: true, plan: license.plan, expiresAt: license.expires_at });
  } catch (error) {
    await client.query("ROLLBACK");
    console.error("Activation failed:", error.message);
    return res.status(500).json({ error: "server_error" });
  } finally {
    client.release();
  }
});

app.post("/v1/licenses/validate", async (req, res) => {
  const { key, deviceId } = req.body || {};
  if (typeof key !== "string" || key.length > 100 || !validDevice(deviceId)) {
    return res.status(400).json({ error: "invalid_request" });
  }
  const result = await pool.query(
    `SELECT l.plan, l.expires_at
       FROM licenses l
       JOIN license_activations a ON a.license_id=l.id
      WHERE l.key_hash=$1 AND a.device_hash=$2 AND a.deactivated_at IS NULL
        AND l.status='active' AND (l.expires_at IS NULL OR l.expires_at > NOW())`,
    [sha256(key.trim().toUpperCase()), sha256(deviceId)]
  );
  if (result.rowCount === 0) return res.status(403).json({ valid: false });
  await pool.query(
    `UPDATE license_activations a SET last_seen_at=NOW()
      FROM licenses l
     WHERE a.license_id=l.id AND l.key_hash=$1 AND a.device_hash=$2 AND a.deactivated_at IS NULL`,
    [sha256(key.trim().toUpperCase()), sha256(deviceId)]
  );
  return res.json({ valid: true, plan: result.rows[0].plan, expiresAt: result.rows[0].expires_at });
});

app.post("/v1/licenses/deactivate", async (req, res) => {
  const { key, deviceId } = req.body || {};
  if (typeof key !== "string" || key.length > 100 || !validDevice(deviceId)) {
    return res.status(400).json({ error: "invalid_request" });
  }
  const result = await pool.query(
    `UPDATE license_activations a SET deactivated_at=NOW()
      FROM licenses l
     WHERE a.license_id=l.id AND l.key_hash=$1 AND a.device_hash=$2 AND a.deactivated_at IS NULL
     RETURNING a.id`,
    [sha256(key.trim().toUpperCase()), sha256(deviceId)]
  );
  return res.json({ deactivated: result.rowCount > 0 });
});

app.use("/admin", adminLimiter, adminOnly);

app.post("/admin/licenses", async (req, res) => {
  const { plan, email, discordUserId, days } = req.body || {};
  if (!["monthly", "lifetime", "admin"].includes(plan)) return res.status(400).json({ error: "invalid_plan" });
  const key = newLicenseKey();
  const duration = plan === "monthly" ? Math.max(1, Math.min(Number(days) || 30, 365)) : null;
  const expiresAt = duration ? new Date(Date.now() + duration * 24 * 60 * 60 * 1000) : null;
  const result = await pool.query(
    `INSERT INTO licenses(key_hash, plan, customer_email, discord_user_id, expires_at)
     VALUES($1, $2, $3, $4, $5) RETURNING id, plan, status, expires_at, created_at`,
    [sha256(key), plan, email || null, discordUserId || null, expiresAt]
  );
  return res.status(201).json({ license: result.rows[0], key });
});

app.post("/admin/licenses/:id/revoke", async (req, res) => {
  const result = await pool.query(
    "UPDATE licenses SET status='revoked', revoked_at=NOW() WHERE id=$1 RETURNING id, status, revoked_at",
    [req.params.id]
  );
  if (result.rowCount === 0) return res.status(404).json({ error: "license_not_found" });
  return res.json({ license: result.rows[0] });
});

const port = Number(process.env.PORT || 8787);
const server = app.listen(port, () => console.log(`Clicker Pro License API listening on :${port}`));
async function shutdown() {
  server.close(async () => {
    await pool.end();
    process.exit(0);
  });
}
process.on("SIGINT", shutdown);
process.on("SIGTERM", shutdown);
