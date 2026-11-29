DROP VIEW IF EXISTS "api"."vwEmailConfirmations";

CREATE VIEW "api"."vwEmailConfirmations" AS
SELECT
    EC."Id"           AS "Id",
    U."FirstName"     AS "FirstName",
    U."LastName"      AS "LastName",
    EC."EmailAddress" AS "EmailAddress",
    EC."ExpiresAt"    AS "ExpiresAt",
    EC."ConfirmedAt"  AS "ConfirmedAt"
FROM "api"."EmailConfirmations" AS EC
    INNER JOIN "api"."Users" AS U
        ON U."Id" = EC."UserId";
