# Laby AI draft generation

Laby AI proposes a website draft for the authenticated tenant. The API returns
the proposal for review; it does not create, save, or publish a site. The user
retains control over any later changes and approval.

## Endpoints

Both endpoints require a valid access token and the `ai.use` permission.

### `POST /api/ai/site-drafts`

Request:

```json
{
  "businessDescription": "La veterinaria Patitas Feliz ofrece consultas y cuidado preventivo para mascotas.",
  "language": "es",
  "tone": "cercano y profesional"
}
```

`businessDescription` is required and must contain 20–2000 characters.
`language` defaults to `es`; the development provider supports Spanish and
English. `tone` is optional and limited to 100 characters.

Success returns an `AiSiteDraftProposal` with business details, pages, sections,
SEO suggestions, a color palette, and design notes. Section `type` values are
restricted to the section contract: `hero`, `about`, `services`, `gallery`,
`testimonials`, `contact`, `form`, `cta`, `whatsapp`, `text`, `image`, and
`footer`. Page counts, text lengths, slugs, colors, and section properties are
validated before the proposal is returned.

If the tenant has exhausted its monthly allowance, the endpoint returns
`429 Too Many Requests` with Problem Details and the `current` and `maximum`
usage values. Invalid request data returns `400` with validation details.

### `GET /api/ai/usage`

Returns the current tenant's monthly generation count, maximum, remaining
allowance, and the next reset time in UTC.

## Providers and usage

`IAiProvider` is the provider boundary. The default configuration is
`Ai:Provider=fake`, a deterministic local provider that produces a useful
multi-page draft without external credentials or network calls. To register
another provider, implement `IAiProvider`, register it with
`AddAiProvider<YourProvider>("your-provider")`, and set `Ai:Provider` to that
registered key. An unknown provider key fails explicitly instead of silently
falling back.

Each successful generation checks and registers one unit against
`PlanLimit.AiGenerationsPerMonth` through `IPlanLimitService`. A failed
generation is not charged. The monthly period and usage isolation are managed
by Billing using the authenticated tenant context.

Successful requests are audited as `ai.draft.generated`. Audit metadata only
contains aggregate page and section counts; it never includes the business
description, proposed text, or other user-provided content.

## API host wiring

`Program.cs` calls `AddAiInfrastructure(builder.Configuration)` and
`app.MapAiEndpoints()`. Agent C added these calls to the platform-owned
`Program.cs` and told Agent A in
[`requests-to-agent-a.md`](coordination/requests-to-agent-a.md).

## From proposal to site

The portal screen *Crear con Laby AI* (`features/sites/create-ai-site`) calls
`POST /api/ai/site-drafts` and lets the user edit the pages, section texts, SEO
and colors. Nothing is stored at that point.

Only when the user approves, the portal sends the edited proposal to
`POST /api/sites/from-ai-proposal` (see [`sites/api.md`](sites/api.md)). That
call creates the site as a **draft**, with its own validation, sanitization and
plan limits. Sites does not reference the AI module: it accepts the proposal
shape as its own input contract.
