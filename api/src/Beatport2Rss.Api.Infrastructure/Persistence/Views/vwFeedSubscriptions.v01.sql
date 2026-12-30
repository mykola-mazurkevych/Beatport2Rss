CREATE VIEW "api"."vwFeedSubscriptions" AS
SELECT
    FS."FeedId",
    FS."SubscriptionId",
    F."UserId",
    F."Slug" AS "FeedSlug",
    FS."CreatedAt",
    S."Type",
    S."Name",
    S."Slug",
    S."BeatportId",
    S."BeatportSlug",
    S."ImageUri",
    C."Name" AS "Country"
FROM "api"."FeedSubscriptions" AS FS
    INNER JOIN "api"."Feeds" AS F
        ON F."Id" = FS."FeedId"
    INNER JOIN "api"."Subscriptions" AS S
        ON S."Id" = FS."SubscriptionId"
    LEFT JOIN "api"."Countries" AS C
        ON C."Id" = S."CountryCode";
