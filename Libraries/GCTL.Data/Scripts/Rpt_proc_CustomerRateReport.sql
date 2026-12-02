CREATE OR ALTER PROCEDURE [dbo].[Rpt_proc_CustomerRateReport]
    @CustomerIds NVARCHAR(MAX) = NULL
AS
BEGIN
    SET NOCOUNT ON;

    -- Parse optional CSV customer IDs
    CREATE TABLE #FilterCustomers (CustomerId NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY);

    IF NULLIF(LTRIM(RTRIM(@CustomerIds)), '') IS NOT NULL
    BEGIN
        INSERT INTO #FilterCustomers (CustomerId)
        SELECT DISTINCT LTRIM(RTRIM(value))
        FROM STRING_SPLIT(@CustomerIds, ',')
        WHERE LTRIM(RTRIM(value)) <> ''
          AND LOWER(LTRIM(RTRIM(value))) NOT IN ('null', 'undefined');
    END

    DECLARE @HasFilter BIT = CASE WHEN EXISTS (SELECT 1 FROM #FilterCustomers) THEN 1 ELSE 0 END;

    -- Distinct customers (first row per CustomerID, ordered by CustomerID)
    CREATE TABLE #Customers (
        CustomerId       NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        CustomerName     NVARCHAR(500) COLLATE DATABASE_DEFAULT NULL,
        CustomerCompany  NVARCHAR(500) COLLATE DATABASE_DEFAULT NULL,
        CustomerAddress  NVARCHAR(MAX) COLLATE DATABASE_DEFAULT NULL,
        Phone            NVARCHAR(200) COLLATE DATABASE_DEFAULT NULL,
        Fax              NVARCHAR(200) COLLATE DATABASE_DEFAULT NULL,
        Email            NVARCHAR(200) COLLATE DATABASE_DEFAULT NULL,
        CustomerPhoto    NVARCHAR(500) COLLATE DATABASE_DEFAULT NULL,
        ContactPerson    NVARCHAR(MAX) COLLATE DATABASE_DEFAULT NULL,
        ContatPerson1    NVARCHAR(500) COLLATE DATABASE_DEFAULT NULL
    );

    INSERT INTO #Customers (
        CustomerId, CustomerName, CustomerCompany, CustomerAddress,
        Phone, Fax, Email, CustomerPhoto, ContactPerson, ContatPerson1
    )
    SELECT
        CustomerID, CustomerName, CustomerCompany, CustomerAddress,
        Phone, FAX, Email, CustomerPhoto, ContactPerson, ContatPerson1
    FROM (
        SELECT
            c.CustomerID, c.CustomerName, c.CustomerCompany, c.CustomerAddress,
            c.Phone, c.FAX, c.Email, c.CustomerPhoto, c.ContactPerson, c.ContatPerson1,
            ROW_NUMBER() OVER (PARTITION BY c.CustomerID ORDER BY c.CustomerID) AS rn
        FROM dbo.Sales_Customer c WITH (NOLOCK)
        WHERE NULLIF(LTRIM(RTRIM(c.CustomerID)), '') IS NOT NULL
          AND (@HasFilter = 0 OR EXISTS (SELECT 1 FROM #FilterCustomers fc WHERE fc.CustomerId = c.CustomerID))
    ) x
    WHERE rn = 1;

    -- Latest costing entry per customer (highest TC)
    CREATE TABLE #LatestCosting (
        CustomerId              NVARCHAR(100) COLLATE DATABASE_DEFAULT PRIMARY KEY,
        CostingId               NVARCHAR(100) COLLATE DATABASE_DEFAULT NULL,
        MinimumAgencyCommission DECIMAL(18, 2) NOT NULL,
        OnInvoiceValue          DECIMAL(18, 2) NOT NULL
    );

    INSERT INTO #LatestCosting (CustomerId, CostingId, MinimumAgencyCommission, OnInvoiceValue)
    SELECT
        CustomerID,
        CostingID,
        ISNULL(MinimumAgencyCommission, 0),
        ISNULL(OnInvoiceValue, 0)
    FROM (
        SELECT
            cwc.CustomerID,
            cwc.CostingID,
            cwc.MinimumAgencyCommission,
            cwc.OnInvoiceValue,
            ROW_NUMBER() OVER (PARTITION BY cwc.CustomerID ORDER BY cwc.TC DESC) AS rn
        FROM dbo.CustomerWiseCostingEntry cwc WITH (NOLOCK)
        INNER JOIN #Customers cust ON cust.CustomerId = cwc.CustomerID
        WHERE NULLIF(LTRIM(RTRIM(cwc.CustomerID)), '') IS NOT NULL
    ) x
    WHERE rn = 1;

    -- Result Set 1: Customer Header + Latest Costing + Formatted ContactPerson
    SELECT
        c.CustomerId,
        ISNULL(NULLIF(c.CustomerName, ''), c.CustomerId) AS CustomerName,
        ISNULL(c.CustomerCompany, '')                    AS CustomerCompany,
        ISNULL(c.CustomerAddress, '')                    AS CustomerAddress,
        ISNULL(c.Phone, '')                              AS Phone,
        ISNULL(c.Fax, '')                                AS Fax,
        ISNULL(c.Email, '')                              AS Email,
        ISNULL(c.CustomerPhoto, '')                      AS CustomerPhoto,
        COALESCE(
            NULLIF(cpAgg.FormattedContacts, ''),
            ISNULL(c.ContatPerson1, '')
        )                                                AS ContactPersonFormatted,
        CAST(CASE WHEN lc.CustomerId IS NOT NULL THEN 1 ELSE 0 END AS BIT) AS HasCosting,
        ISNULL(lc.MinimumAgencyCommission, 0)            AS MinimumAgencyCommission,
        ISNULL(lc.OnInvoiceValue, 0)                     AS OnInvoiceValue
    FROM #Customers c
    LEFT JOIN #LatestCosting lc ON lc.CustomerId = c.CustomerId
    OUTER APPLY (
        SELECT STRING_AGG(CAST(cpLine.LineText AS NVARCHAR(MAX)), ',' + CHAR(13) + CHAR(10)) AS FormattedContacts
        FROM STRING_SPLIT(ISNULL(c.ContactPerson, ''), ',') s
        INNER JOIN dbo.Sales_ContactPerson cp WITH (NOLOCK) ON cp.CPID = LTRIM(RTRIM(s.value))
        LEFT JOIN dbo.HRM_Def_Designation d WITH (NOLOCK) ON d.DesignationCode = cp.DesignationCode
        CROSS APPLY (
            SELECT CONCAT_WS(', ',
                NULLIF(LTRIM(RTRIM(cp.ContactPersonName)), ''),
                NULLIF(LTRIM(RTRIM(d.DesignationName)), ''),
                NULLIF(LTRIM(RTRIM(cp.ContactPersonMobile)), ''),
                NULLIF(LTRIM(RTRIM(cp.ContactPersonEmail)), '')
            ) AS LineText
        ) cpLine
        WHERE NULLIF(LTRIM(RTRIM(s.value)), '') IS NOT NULL
          AND NULLIF(cpLine.LineText, '') IS NOT NULL
    ) cpAgg
    ORDER BY c.CustomerId;

    -- Result Set 2: Costing Detail Items per Customer
    -- Rule: detail belongs to a customer if CostingID matches customer's latest costing OR detail.CustomerID = customer
    -- Preserves DB TC order and avoids duplicates per (CustomerId, DetailTC)
    ;WITH OwnerByCosting AS (
        SELECT CostingId, MIN(CustomerId) AS OwnerCustomerId
        FROM #LatestCosting
        WHERE NULLIF(LTRIM(RTRIM(CostingId)), '') IS NOT NULL
        GROUP BY CostingId
    ),
    MatchedDetails AS (
        -- Match via latest CostingID
        SELECT
            oc.OwnerCustomerId AS CustomerId,
            d.TC               AS DetailTc,
            d.CHCID            AS ChcId,
            d.BillAmount       AS BillAmount
        FROM dbo.CustomerWiseCostingDetailsEntry d WITH (NOLOCK)
        INNER JOIN OwnerByCosting oc ON oc.CostingId = d.CostingID
        UNION
        -- Match directly via CustomerID
        SELECT
            c.CustomerId       AS CustomerId,
            d.TC               AS DetailTc,
            d.CHCID            AS ChcId,
            d.BillAmount       AS BillAmount
        FROM dbo.CustomerWiseCostingDetailsEntry d WITH (NOLOCK)
        INNER JOIN #Customers c ON c.CustomerId = d.CustomerID
    )
    SELECT
        md.CustomerId,
        ISNULL(md.ChcId, '') AS ChcId,
        COALESCE(NULLIF(chc.CHCHead, ''), NULLIF(md.ChcId, ''), '-') AS ChcHead,
        md.BillAmount
    FROM MatchedDetails md
    LEFT JOIN dbo.CustomerHandilingCharge chc WITH (NOLOCK) ON chc.CHCID = md.ChcId
    ORDER BY md.CustomerId, md.DetailTc;
END
GO
