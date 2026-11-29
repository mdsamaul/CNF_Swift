-- usp_GetHolidayList
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[usp_GetHolidayList]
(
    @Year INT = NULL,
    @Month INT = NULL
)
AS
BEGIN
    SET NOCOUNT ON;

    SET @Year = ISNULL(
        @Year,
        (
            SELECT MAX(YEAR(StartDate))
            FROM dbo.Holidays
        )
    );

    SELECT
        HolidayID,
        HolidayTitle,
        HolidayDescription,
        StartDate,
        EndDate,
        TotalDays,
        StatusID
    FROM dbo.Holidays
    WHERE YEAR(StartDate) = @Year
      AND (
            @Month IS NULL
            OR MONTH(StartDate) = @Month
      )
    ORDER BY StartDate;
END;
GO
