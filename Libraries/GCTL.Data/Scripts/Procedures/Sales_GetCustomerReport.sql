-- Sales_GetCustomerReport
-- Exported from database GCTL_ERP_DB_Swift_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[Sales_GetCustomerReport]
    @CustomerID     NVARCHAR(MAX) = NULL,
    @CustomerTypeID NVARCHAR(MAX) = NULL,
    @CompanyCode    NVARCHAR(50)  = NULL,
    @IncludePhoto   BIT           = 1
AS
BEGIN
    SET NOCOUNT ON;

    -- filter list ek bar split
    CREATE TABLE #ids   (v NVARCHAR(50) PRIMARY KEY);
    CREATE TABLE #types (v NVARCHAR(50) PRIMARY KEY);

    IF NULLIF(@CustomerID, '') IS NOT NULL
        INSERT #ids SELECT DISTINCT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@CustomerID, ',');
    IF NULLIF(@CustomerTypeID, '') IS NOT NULL
        INSERT #types SELECT DISTINCT LTRIM(RTRIM(value)) FROM STRING_SPLIT(@CustomerTypeID, ',');

    -- age customer filter, tarpor onno kaj
    SELECT c.CustomerID, c.CustomerName, c.CustomerAddress, c.Phone, c.FAX, c.Email,
           c.CustomerPhoto,
           c.CustomerDigitalSignature,
           c.CustomerType AS CustomerTypeID, c.CompanyCode, c.ContactPerson
    INTO #Cust
    FROM dbo.Sales_Customer c
    WHERE (NOT EXISTS (SELECT 1 FROM #ids)   OR c.CustomerID   IN (SELECT v FROM #ids))
      AND (NOT EXISTS (SELECT 1 FROM #types) OR c.CustomerType IN (SELECT v FROM #types))
      AND (NULLIF(@CompanyCode, '') IS NULL  OR c.CompanyCode = @CompanyCode);

    CREATE CLUSTERED INDEX IX_Cust ON #Cust(CustomerID);

    ;WITH CTE_ContactRaw AS
    (
        SELECT c.CustomerID,
            STUFF(CONCAT(
                CASE WHEN NULLIF(LTRIM(RTRIM(cp.ContactPersonName)), '')   IS NOT NULL THEN ', ' + LTRIM(RTRIM(cp.ContactPersonName))   ELSE '' END,
                CASE WHEN NULLIF(LTRIM(RTRIM(d.DesignationName)), '')      IS NOT NULL THEN ', ' + LTRIM(RTRIM(d.DesignationName))      ELSE '' END,
                CASE WHEN NULLIF(LTRIM(RTRIM(cp.ContactPersonMobile)), '') IS NOT NULL THEN ', ' + LTRIM(RTRIM(cp.ContactPersonMobile)) ELSE '' END,
                CASE WHEN NULLIF(LTRIM(RTRIM(cp.ContactPersonEmail)), '')  IS NOT NULL THEN ', ' + LTRIM(RTRIM(cp.ContactPersonEmail))  ELSE '' END
            ), 1, 2, '') AS ContactBlock
        FROM #Cust c
        CROSS APPLY STRING_SPLIT(c.ContactPerson, ',') s
        JOIN dbo.Sales_ContactPerson cp ON cp.CPID = LTRIM(RTRIM(s.value))          -- column er upor function nai
        LEFT JOIN dbo.HRM_Def_Designation d ON d.DesignationCode = cp.DesignationCode
        WHERE NULLIF(c.ContactPerson, '') IS NOT NULL
    ),
    CTE_ContactAgg AS
    (
        SELECT CustomerID,
               STRING_AGG(ContactBlock, ',' + CHAR(13) + CHAR(10)) AS ContactPersonText
        FROM CTE_ContactRaw
        GROUP BY CustomerID
    )
    SELECT
        ROW_NUMBER() OVER (ORDER BY c.CustomerID) AS SN,
        c.CustomerID, c.CustomerName,
        c.CustomerAddress AS Address, c.Phone, c.FAX, c.Email,
        c.CustomerPhoto   AS Photo,
        c.CustomerPhoto   AS CustomerPhoto,
        c.CustomerDigitalSignature,
        ISNULL(ca.ContactPersonText, '') AS ContactPerson,
        c.CustomerTypeID,
        ct.CustomerType AS CustomerTypeName,
        c.CompanyCode, comp.CompanyName, comp.Address1 AS CompanyAddress1
    FROM #Cust c
    LEFT JOIN dbo.Sales_Def_CustomerType ct ON ct.CustomerTypeID = c.CustomerTypeID
    LEFT JOIN dbo.Core_Company comp         ON comp.CompanyCode  = c.CompanyCode
    LEFT JOIN CTE_ContactAgg ca             ON ca.CustomerID     = c.CustomerID
    ORDER BY c.CustomerID;
END
GO
