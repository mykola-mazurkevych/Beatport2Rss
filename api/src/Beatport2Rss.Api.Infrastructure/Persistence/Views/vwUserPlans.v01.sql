DROP VIEW IF EXISTS "api"."vwUserPlans";

CREATE VIEW "api"."vwUserPlans" AS
SELECT
    P."Id"                      AS "Id",
    P."CreatedAt"               AS "CreatedAt",
    P."Name"                    AS "Name",
    P."MaxFeedsPerUser"         AS "MaxFeedsPerUser",
    P."MaxSubscriptionsPerFeed" AS "MaxSubscriptionsPerFeed",
    P."IsHidden"                AS "IsHidden"
FROM "api"."UserPlans" AS P;
