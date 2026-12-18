# ADR 0003: Refresh Token Rotation and Web Session Coordination

## Status

Accepted

## Context

The API can commit a refresh-token rotation before Web receives the response
or saves the updated session ticket to Redis. A later request may then read a
ticket that still contains the previous refresh token. Concurrent browser
requests can also read the same ticket when its access token is due for
renewal.

## Decision

Web stores API tokens and a rotation ID in a protected server-side session
ticket in Redis. It assigns a fresh rotation ID when it stores a new token
pair and reuses the stored ID when retrying a refresh from the same ticket.
Within one Web instance, refresh and ticket removal use the same local lock
for a session. After acquiring the lock, Web rereads the ticket and checks
again whether a refresh is needed.

The API derives the replacement refresh token deterministically using
HKDF-SHA256 with a dedicated rotation key, the submitted refresh token, the
session ID, and the rotation ID. The session record stores the current
refresh-token hash and expiry.

- If the submitted token matches the current hash and the session is still
  valid, the API saves the replacement hash and expiry before returning the
  tokens.
- If the derived replacement matches the current hash and the session is
  still valid, the API treats the request as a retry. It returns the same
  refresh token and issues an access token without extending the stored
  refresh-token expiry.
- If the token matches neither condition or the refresh token has expired,
  the API deletes the session and rejects the refresh.

Persistent sessions also have a fixed absolute expiration. Their stored
refresh-token expiry tracks the inactivity deadline, capped by that absolute
expiration. The API checks both deadlines during authentication. Expired
persistent sessions rejected at that point are removed by scheduled cleanup.
Only an explicit activity request extends the inactivity deadline. Web sends
it after successful protected page navigation.

## Alternatives

- Generate a random replacement on every successful refresh. This would need
  a separate recovery mechanism if the API commits a rotation and Web loses
  the response.
- Persist a recoverable replacement token or refresh response for retries.
  This would introduce additional sensitive state and retention rules.
- Coordinate ticket updates across Web replicas. This would allow horizontal
  scaling but requires coordination for refresh, ticket writes, and logout.

## Consequences

- A retry from the same ticket can recover the replacement while its hash
  remains current and unexpired. A subsequent rotation ends that recovery
  window.
- API instances must share the dedicated rotation key, including across
  restarts. Changing the key prevents recovery of a replacement derived
  using the previous key.
- The Web lock coordinates requests within one process. Shared Redis storage
  alone leaves refresh and logout uncoordinated across replicas. Run one Web
  instance until cross-instance coordination is implemented
  ([#155](https://github.com/mykola-mazurkevych/Beatport2Rss/issues/155)).
