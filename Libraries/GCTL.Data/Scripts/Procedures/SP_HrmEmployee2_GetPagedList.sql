-- SP_HrmEmployee2_GetPagedList
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

-- =============================================
-- Stored Procedure: SP_HrmEmployee2_GetPagedList
-- Description: Server-side pagination with search & sort
--              for HRM Employee list (millions of rows safe)
-- =============================================

CREATE OR ALTER PROCEDURE [dbo].[SP_HrmEmployee2_GetPagedList]
    @PageNumber     INT             = 1,
    @PageSize       INT             = 10,
    @SortColumn     NVARCHAR(50)    = 'AutoId',
    @SortDirection  NVARCHAR(4)     = 'DESC',   -- 'ASC' or 'DESC'
    @SearchValue    NVARCHAR(200)   = ''        -- global search
AS
BEGIN
    SET NOCOUNT ON;

    -- �� Sanitise sort column to prevent SQL injection �������������������������
    SET @SortColumn = CASE @SortColumn
        WHEN 'AutoId'          THEN 'e.AutoId'
        WHEN 'EmployeeId'      THEN 'e.EmployeeID'
        WHEN 'FirstName'       THEN 'e.FirstName'
        WHEN 'LastName'        THEN 'e.LastName'
        WHEN 'NationalIdno'    THEN 'e.NationalIDNo'
        WHEN 'Telephone'       THEN 'e.Telephone'
        ELSE 'e.AutoId'
    END;

    SET @SortDirection = CASE UPPER(@SortDirection)
        WHEN 'ASC' THEN 'ASC'
        ELSE            'DESC'
    END;

    SET @SearchValue = LTRIM(RTRIM(ISNULL(@SearchValue, '')));

    DECLARE @Offset INT = (@PageNumber - 1) * @PageSize;

    -- �� 1. TotalRecords: pure HRM_Employee count, NO joins, NO filter ���������
    --    Photo/Signature LEFT JOIN ???? duplicate ???, ??? ???? ??? table count
    DECLARE @TotalRecords INT;
    SELECT @TotalRecords = COUNT(*) FROM HRM_Employee;

    -- �� 2. Base CTE �����������������������������������������������������������
    --    Photo & Signature: OUTER APPLY TOP 1  duplicate row ?????? ???
    WITH BaseCTE AS
    (
        SELECT
            e.AutoId,
            e.EmployeeID,
            e.FirstName,
            e.LastName,
            e.FirstNameBangla,
            e.LastNameBangla,
            e.FatherName,
            e.MotherName,
            e.DateOfBirthCertificate,
            e.DateOfBirthOrginal,
            e.BirthCertificateNo,
            e.PlaceOfBirth,
            e.NationalIDNo,
            e.PersonalEmail,
            e.Telephone,
            ISNULL(s.Sex,         '') AS SexCode,
            ISNULL(n.Nationality, '') AS NationalityCode,

            -- �� Photo (TOP 1 via OUTER APPLY  always 1 row per employee) ����
            CASE WHEN p.EmployeeID IS NOT NULL THEN 1 ELSE 0 END AS HasPhoto,
            p.ImgType            AS PhotoImgType,
            p.Photo              AS PhotoBytes,

            -- �� Signature (same pattern) ��������������������������������������
            CASE WHEN sig.EmployeeID IS NOT NULL THEN 1 ELSE 0 END AS HasSignature,
            sig.ImgType          AS SignImgType,
            sig.DigitalSignature AS SignBytes

        FROM HRM_Employee e

        LEFT JOIN HRM_Def_Sex         s ON s.SexCode         = e.SexCode
        LEFT JOIN HRM_Def_Nationality n ON n.NationalityCode = e.NationalityCode

        -- OUTER APPLY TOP 1: ???? employee ?? ?? photo ?????, ????? ??? row ????
        OUTER APPLY (
            SELECT TOP 1 EmployeeID, ImgType, Photo
            FROM HRM_EmployeePhoto
            WHERE EmployeeID = e.EmployeeID
            ORDER BY (SELECT NULL)   -- ?????? ??? ???; latest ?? ???? ORDER BY AutoId DESC ???
        ) p

        -- OUTER APPLY TOP 1: signature ?? ????? ???
        OUTER APPLY (
            SELECT TOP 1 EmployeeID, ImgType, DigitalSignature
            FROM HRM_EmpDigitalSignature
            WHERE EmployeeID = e.EmployeeID
            ORDER BY (SELECT NULL)
        ) sig

        WHERE @SearchValue = ''
           OR e.EmployeeID   LIKE '%' + @SearchValue + '%'
           OR e.FirstName    LIKE '%' + @SearchValue + '%'
           OR e.LastName     LIKE '%' + @SearchValue + '%'
           OR e.NationalIDNo LIKE '%' + @SearchValue + '%'
           OR e.Telephone    LIKE '%' + @SearchValue + '%'
           OR s.Sex          LIKE '%' + @SearchValue + '%'
           OR n.Nationality  LIKE '%' + @SearchValue + '%'
    ),

    -- �� 3. FilteredRecords: BaseCTE count (search applied, no duplicate) ������
    FilteredCountCTE AS
    (
        SELECT COUNT(*) AS FilteredRecords FROM BaseCTE
    )

    -- �� 4. Paged result + both counts in every row ����������������������������
    SELECT
        b.*,
        @TotalRecords     AS TotalRecords,
        f.FilteredRecords AS FilteredRecords
    FROM  BaseCTE b
    CROSS JOIN FilteredCountCTE f
    ORDER BY
        CASE WHEN @SortColumn = 'e.AutoId'       AND @SortDirection = 'ASC'  THEN b.AutoId       END ASC,
        CASE WHEN @SortColumn = 'e.AutoId'       AND @SortDirection = 'DESC' THEN b.AutoId       END DESC,
        CASE WHEN @SortColumn = 'e.EmployeeID'   AND @SortDirection = 'ASC'  THEN b.EmployeeID   END ASC,
        CASE WHEN @SortColumn = 'e.EmployeeID'   AND @SortDirection = 'DESC' THEN b.EmployeeID   END DESC,
        CASE WHEN @SortColumn = 'e.FirstName'    AND @SortDirection = 'ASC'  THEN b.FirstName    END ASC,
        CASE WHEN @SortColumn = 'e.FirstName'    AND @SortDirection = 'DESC' THEN b.FirstName    END DESC,
        CASE WHEN @SortColumn = 'e.LastName'     AND @SortDirection = 'ASC'  THEN b.LastName     END ASC,
        CASE WHEN @SortColumn = 'e.LastName'     AND @SortDirection = 'DESC' THEN b.LastName     END DESC,
        CASE WHEN @SortColumn = 'e.NationalIDNo' AND @SortDirection = 'ASC'  THEN b.NationalIdno END ASC,
        CASE WHEN @SortColumn = 'e.NationalIDNo' AND @SortDirection = 'DESC' THEN b.NationalIdno END DESC,
        CASE WHEN @SortColumn = 'e.Telephone'    AND @SortDirection = 'ASC'  THEN b.Telephone    END ASC,
        CASE WHEN @SortColumn = 'e.Telephone'    AND @SortDirection = 'DESC' THEN b.Telephone    END DESC,
        b.AutoId DESC   -- tiebreaker
    OFFSET @Offset ROWS
    FETCH NEXT @PageSize ROWS ONLY;

END;
GO
