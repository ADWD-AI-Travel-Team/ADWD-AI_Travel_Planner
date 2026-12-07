# Feature 2 API contract — `GET /auth/csrf`

This file is the specification for this endpoint. If implementation disagrees,
the implementation is wrong. If this file is wrong, change it in a separately
reviewed commit that records why.

## 1. Conventions

- This endpoint is unversioned under `/auth`.
- Requests and responses use JSON, UTF-8.
- Unknown response fields are ignored by clients.
- Unknown request properties and unknown query parameters are rejected.
- JSON property names are case-sensitive.
- Application errors use RFC 9457 `application/problem+json`.

## 2. Errors

Every 4xx or 5xx response is a Problem Details object:

```json
{
  "type": "https://ai-travel.example/problems/internal",
  "title": "Internal error",
  "status": 500,
  "detail": "An unexpected error occurred."
}
```

| Member | Rule |
| --- | --- |
| `type` | Stable absolute problem URI; no unlisted values are allowed. |
| `title` | Stable title paired with `type`. |
| `status` | Integer equal to the HTTP status. |
| `detail` | Safe description of this occurrence; never a stack trace or secret. |
| `instance` | This request path: `/auth/csrf`. |

## 3. Resources

**CSRFToken**

```json
{ "requestToken": "opaque-short-lived-token" }
```

- `requestToken` is required and nonempty.
- It is an anti-forgery credential, not an authentication credential.
- It must not be accepted as a session token.

## 4. Endpoint

### 4.1 `GET /auth/csrf`

#### Request

- Method: `GET`.
- Path: `/auth/csrf`.
- Authentication: public.
- Headers: `Accept: application/json` is recommended.
- Query parameters: none.
- Body: none.

An unknown query parameter is `400`.

#### Processing

Issue a short-lived anti-forgery request token associated with the browser
request context.

#### Responses

- `200 application/json`

```http
Cache-Control: no-store
```

```json
{ "requestToken": "opaque-short-lived-token" }
```

#### Error statuses

| Condition | Status | `type` |
| --- | --- | --- |
| Unexpected failure | 500 | `https://ai-travel.example/problems/internal` |
| Unknown query parameter | 400 | `https://ai-travel.example/problems/validation` |

#### Lists

Not applicable.

#### Retries

Safe and repeatable. A repeated call may issue a different token and creates no
account or session state. The browser must use the token associated with its
current request context.

## 5. Versions

- Additive response fields and additive problem types are compatible changes.
- Renaming or removing `requestToken`, changing its type or changing its
  meaning requires a new version.
- The old contract remains available until a `Sunset` date is announced.
