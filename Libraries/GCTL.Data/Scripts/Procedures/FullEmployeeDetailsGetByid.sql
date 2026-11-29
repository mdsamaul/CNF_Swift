-- FullEmployeeDetailsGetByid
-- Exported from database GCTL_ERP_DB_FORMOSA_2026 (current live version).
-- Safe to run multiple times (CREATE OR ALTER).
SET ANSI_NULLS ON;
GO
SET QUOTED_IDENTIFIER ON;
GO

CREATE OR ALTER PROCEDURE [dbo].[FullEmployeeDetailsGetByid]
    @EmployeeCode NVARCHAR(50)
AS
BEGIN
    SET NOCOUNT ON;

    DECLARE @HighestExamTitle     NVARCHAR(200) = '';
    DECLARE @HighestInstitute     NVARCHAR(200) = '';
    DECLARE @HighestBoard         NVARCHAR(200) = '';
    DECLARE @HighestGroup         NVARCHAR(100) = '';
    DECLARE @HighestResult        NVARCHAR(100) = '';
    DECLARE @HighestCgpa          NVARCHAR(20)  = '';
    DECLARE @HighestScaleOf       NVARCHAR(20)  = '';
    DECLARE @HighestYearOfPassing NVARCHAR(10)  = '';
    DECLARE @HighestDuration      NVARCHAR(20)  = '';
    DECLARE @HighestDurationType  NVARCHAR(50)  = '';
    DECLARE @HighestAchievement   NVARCHAR(200) = '';

    SELECT TOP 1
        @HighestExamTitle     = ISNULL(ExamTitleCode, ''),
        @HighestInstitute     = ISNULL(InstitueCode, ''),
        @HighestBoard         = ISNULL(BoardCode, ''),
        @HighestGroup         = ISNULL(GroupCode, ''),
        @HighestResult        = ISNULL(ResultDivision, ''),
        @HighestCgpa          = ISNULL(CAST(CgpaMarks AS NVARCHAR), ''),
        @HighestScaleOf       = ISNULL(CAST(ScaleOf AS NVARCHAR), ''),
        @HighestYearOfPassing = ISNULL(CAST(YearofPasssing AS NVARCHAR), ''),
        @HighestDuration      = ISNULL(CAST(Dueration AS NVARCHAR), ''),
        @HighestDurationType  = ISNULL(DuratioinType, ''),
        @HighestAchievement   = ISNULL(Achievment, '')
    FROM HRM_EmployeeEducation
    WHERE EmployeeID = @EmployeeCode
    ORDER BY YearofPasssing DESC;   

    -- �� Main Query ��
    SELECT

        -- �� Company ��
        ISNULL(offi.CompanyCode, '')                        AS CompanyCode,
        ISNULL(com.CompanyName, '')                         AS CompanyName,
        ISNULL(com.Address1, '')                            AS Address1,
        ISNULL(com.Country, '')                             AS CompanyCountry,
        ISNULL(com.Address1, '')                            AS CompanyAddress,     

        -- �� Employee Basic ��
        ISNULL(emp.EmployeeID, '')                          AS EmployeeID,
        ISNULL(emp.FirstName + ' ' + emp.LastName, '')      AS EmployeeName,
        ISNULL(emp.FirstName, '')                           AS FirstName,
        ISNULL(emp.LastName, '')                            AS LastName,
        ISNULL(emp.FatherName, '')                          AS FatherName,
        ISNULL(emp.MotherName, '')                          AS MotherName,
        ISNULL(emp.FathersOccupation, '')                   AS FathersOccupation,
        ISNULL(emp.MothersOccupation, '')                   AS MothersOccupation,
        ISNULL(CASE WHEN emp.DateOfBirthCertificate = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, emp.DateOfBirthCertificate, 103) END, '')
                                                            AS DateOfBirthCertificate,
        ISNULL(CASE WHEN emp.DateOfBirthOrginal = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, emp.DateOfBirthOrginal, 103) END, '')
                                                            AS DateOfBirthOrginal,
        ISNULL(emp.PlaceOfBirth, '')                        AS PlaceOfBirth,
        ISNULL(emp.NationalIDNO, '')                        AS NationalIDNO,
        ISNULL(emp.BirthCertificateNo, '')                  AS BirthCertificateNo,
        ISNULL(emp.NoOfSon, '')                             AS NoOfSon,
        ISNULL(emp.NoOfDaughters, '')                       AS NoOfDaughters,
        ISNULL(emp.Telephone, '')                           AS Telephone,
        ISNULL(emp.TINNo, '')                               AS TINNo,
        ISNULL(emp.ExtraCurriActivities, '')                AS ExtraCurricularActivities,
        ISNULL(emp.PersonalEmail, '')                       AS PersonalEmail,
        ISNULL(emp.CardNo, '')                              AS CardNo,

        -- �� Personal Details (Code + Name) ��
        ISNULL(emp.SexCode, '')                             AS GenderCode,
        ISNULL(sex.Sex, '')                                 AS Gender,
        ISNULL(emp.MaritalStatusCode, '')                   AS MaritalStatusCode,
        ISNULL(ms.MaritalStatus, '')                        AS MaritalStatus,
        ISNULL(emp.BloodGroupCode, '')                      AS BloodGroupCode,
        ISNULL(bg.BloodGroup, '')                           AS BloodGroup,
        ISNULL(emp.NationalityCode, '')                     AS NationalityCode,
        ISNULL(nat.Nationality, '')                         AS Nationality,
        ISNULL(emp.ReligionCode, '')                        AS ReligionCode,
        ISNULL(rel.Religion, '')                            AS Religion,

        -- �� Additional Info ��
        ISNULL(add_info.PassportNo, '')                     AS PassportNo,
        ISNULL(CASE WHEN add_info.PassportExpiryDate = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, add_info.PassportExpiryDate, 103) END, '')
                                                            AS PassportExpiryDate,
        ISNULL(add_info.LicenseNo, '')                      AS DrivingLicenseNo,
        ISNULL(CASE WHEN add_info.LicenseExpireDate = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, add_info.LicenseExpireDate, 103) END, '')
                                                            AS DrivingLicenseExpiryDate,
        ISNULL(add_info.WorkPermitNo, '')                   AS WorkPermitNo,
        ISNULL(add_info.WorkPermitType, '')                 AS WorkPermitType,
        ISNULL(add_info.WpEffectiveDate, '')                AS WpEffectiveDate,
        ISNULL(add_info.WpExpireDate, '')                   AS WpExpireDate,

        -- �� Official Info (Code + Name) ��
        ISNULL(offi.BranchCode, '')                         AS BranchCode,
        ISNULL(cb.BranchName, '')                           AS BranchName,
        ISNULL(offi.DivisionCode, '')                       AS DivisionCode,
        ISNULL(div.DivisionName, '')                        AS DivisionName,
        ISNULL(offi.DepartmentCode, '')                     AS DepartmentCode,
        ISNULL(dept.DepartmentName, '')                     AS DepartmentName,
        ISNULL(offi.DesignationCode, '')                    AS DesignationCode,
        ISNULL(desi.DesignationName, '')                    AS DesignationName,
        ISNULL(offi.EmpTypeCode, '')                        AS EmployeeTypeCode,
        ISNULL(et.EmpTypeName, '')                          AS EmployeeType,
        ISNULL(CAST(offi.EmploymentNatureId AS NVARCHAR), '') AS EmploymentNatureId,
        ISNULL(en.EmploymentNature, '')                     AS EmploymentNature,
        ISNULL(offi.GradeCode, '')                          AS GradeCode,
        ISNULL(grade.GradeName, '')                         AS GradeNo,
        ISNULL(offi.GrossSalary, 0)                         AS GrossSalary,
        ISNULL(offi.JoiningSalary, 0)                       AS JoiningSalary,
        ISNULL(offi.ShiftCode, '')                          AS ShiftCode,
        ISNULL(se.ShiftName, '')                            AS ShiftName,
        ISNULL(offi.ClientId, '')                           AS ClientIdRaw,
        CASE
            WHEN ISNULL(offi.ModeOfPaymentInBankPercentage, 0) = 100 THEN 'Bank'
            WHEN ISNULL(offi.ModeOfPaymentInBankPercentage, 0) = 0   THEN 'Cash'
            ELSE 'Partial Bank'
        END                                                 AS ModeOfPayment,
        ISNULL(offi.ModeOfPaymentInBankPercentage, 0)       AS ModeOfPaymentInBankPercentage,

        -- �� Employee Status ��
        ISNULL(CAST(offi.EmployeeStatus AS NVARCHAR), '')   AS EmployeeStatusId,
        ISNULL(es.EmployeeStatus, '')                       AS EmployeeStatus,

        -- �� Supervisor & HOD ��
        ISNULL(offi.ReportingTo, '')                        AS ImmediateSupervisorID,
        ISNULL(Supervisor.FirstName + ' ' + Supervisor.LastName, '') AS ImmediateSupervisor,
        ISNULL(offi.HOD, '')                                AS HeadOfDepartmentID,
        ISNULL(HOD.FirstName + ' ' + HOD.LastName, '')      AS HeadOfDepartment,

        -- �� Official Contact & Dates ��
        ISNULL(offi.MobileNo, '')                           AS OfficialPhone,
        ISNULL(offi.Email, '')                              AS OfficialEmail,
        ISNULL(offi.PayId, '')                              AS PayId,
        ISNULL(offi.AttendenceId, '')                       AS AttendenceId,
        ISNULL(offi.AppointmentLetterNo, '')                AS AppointmentLetterNo,
        ISNULL(CASE WHEN offi.AppointmentLetterDate = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, offi.AppointmentLetterDate, 103) END, '')
                                                            AS AppointmentLetterDate,
        ISNULL(CASE WHEN offi.JoiningDate = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, offi.JoiningDate, 103) END, '')
                                                            AS JoiningDate,
        ISNULL(offi.ProbationPeriodType, '')                AS ProbationPeriodType,
        ISNULL(CAST(offi.ProbationPeriod AS VARCHAR), '')   AS ProbationPeriod,
        ISNULL(CASE WHEN offi.ProbationEffectDate = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, offi.ProbationEffectDate, 103) END, '')
                                                            AS ProbationEndDate,
        ISNULL(CASE WHEN offi.ConfirmeDate = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, offi.ConfirmeDate, 103) END, '')
                                                            AS ConfirmationDate,
        ISNULL(offi.ConfirmationRefNo, '')                  AS ConfirmationRefNo,
        ISNULL(CASE WHEN offi.ContractEndDate = '1900-01-01' THEN ''
                    ELSE CONVERT(NVARCHAR, offi.ContractEndDate, 103) END, '')
                                                            AS ContractEndDate,

        -- �� Eligibility Flags ��
        ISNULL(offi.IsLunchBilEligible, '')                 AS IsLunchBilEligible,
        ISNULL(offi.IsOverTimeEligible, '')                 AS IsOverTimeEligible,
        ISNULL(offi.IsExtraDutyEligible, '')                AS IsExtraDutyEligible,
        ISNULL(offi.IsGovtHolidayEligible, '')              AS IsGovtHolidayEligible,
        ISNULL(offi.IsAttendanceBonusEligible, '')          AS IsAttendanceBonusEligible,

        -- �� Service Length ��
        ISNULL(
            CASE
                WHEN offi.JoiningDate IS NULL OR offi.JoiningDate = '1900-01-01' THEN ''
                ELSE
                    CAST(
                        DATEDIFF(YEAR, offi.JoiningDate,
                            CASE WHEN MONTH(offi.JoiningDate) * 100 + DAY(offi.JoiningDate)
                                      > MONTH(ISNULL(sep.SeparationDate, GETDATE())) * 100 + DAY(ISNULL(sep.SeparationDate, GETDATE()))
                                 THEN DATEADD(YEAR, -1, ISNULL(sep.SeparationDate, GETDATE()))
                                 ELSE ISNULL(sep.SeparationDate, GETDATE())
                            END
                        ) AS NVARCHAR
                    ) + ' year ' +
                    CAST(
                        DATEDIFF(MONTH,
                            DATEADD(YEAR,
                                DATEDIFF(YEAR, offi.JoiningDate,
                                    CASE WHEN MONTH(offi.JoiningDate) * 100 + DAY(offi.JoiningDate)
                                              > MONTH(ISNULL(sep.SeparationDate, GETDATE())) * 100 + DAY(ISNULL(sep.SeparationDate, GETDATE()))
                                         THEN DATEADD(YEAR, -1, ISNULL(sep.SeparationDate, GETDATE()))
                                         ELSE ISNULL(sep.SeparationDate, GETDATE())
                                    END
                                ),
                                offi.JoiningDate
                            ),
                            CASE WHEN DAY(offi.JoiningDate) > DAY(ISNULL(sep.SeparationDate, GETDATE()))
                                 THEN DATEADD(MONTH, -1, ISNULL(sep.SeparationDate, GETDATE()))
                                 ELSE ISNULL(sep.SeparationDate, GETDATE())
                            END
                        ) % 12 AS NVARCHAR
                    ) + ' month ' +
                    CAST(
                        DATEDIFF(DAY,
                            DATEADD(MONTH,
                                DATEDIFF(MONTH, offi.JoiningDate, ISNULL(sep.SeparationDate, GETDATE())),
                                offi.JoiningDate
                            ),
                            ISNULL(sep.SeparationDate, GETDATE())
                        ) AS NVARCHAR
                    ) + ' days'
            END, ''
        )                                                   AS ServiceLength,

        ISNULL(CASE WHEN sep.SeparationDate IS NULL THEN ''
                    ELSE CONVERT(NVARCHAR, sep.SeparationDate, 103) END, '')
                                                            AS LeavingDate,

        -- �� Present Address (Full Detail) ��
        ISNULL(con.PresentAddress, '')                      AS PresentAddress,
        ISNULL(con.PresentPostOffice, '')                   AS PresentPostOffice,
        ISNULL(con.PresentThana, '')                        AS PresentThana,
        ISNULL(con.PresentPostCode, '')                     AS PresentPostCode,
        ISNULL(con.PresentDistrict, '')                     AS PresentDistrict,
        ISNULL(con.PresentMobile, '')                       AS PresentMobile,
        ISNULL(con.PresentPhone, '')                        AS PresentPhone,
        ISNULL(con.PresentFax, '')                          AS PresentFax,
        ISNULL(con.PresentEmail, '')                        AS PresentEmail,
        ISNULL(con.PresentAddressBangla, '')                AS PresentAddressBangla,

        -- �� Permanent Address (Full Detail) ��
        ISNULL(con.ParmanentAddress, '')                    AS ParmanentAddress,
        ISNULL(con.ParmanentPostOffice, '')                 AS ParmanentPostOffice,
        ISNULL(con.ParmanentThana, '')                      AS ParmanentThana,
        ISNULL(con.ParmanentPostCode, '')                   AS ParmanentPostCode,
        ISNULL(con.ParmanentDistrict, '')                   AS ParmanentDistrict,
        ISNULL(con.ParmanentPhone, '')                      AS ParmanentPhone,
        ISNULL(con.ParmanentAddressBangla, '')              AS ParmanentAddressBangla,

        -- �� Emergency Contact 1 ��
        ISNULL(con.EmContactName1, '')                      AS EmContactName1,
        ISNULL(con.EmContactRelation1, '')                  AS EmContactRelation1Code,
        ISNULL(re1.Relationship, '')                        AS EmContactRelation1,
        ISNULL(con.EmContactMobile1, '')                    AS EmContactMobile1,
        ISNULL(con.EmContactPhone1, '')                     AS EmContactPhone1,
        ISNULL(con.EmContactEmail, '')                      AS EmContactEmail,

        -- �� Emergency Contact 2 ��
        ISNULL(con.EmContactName2, '')                      AS EmContactName2,
        ISNULL(con.EmContactRelation2, '')                  AS EmContactRelation2Code,
        ISNULL(re2.Relationship, '')                        AS EmContactRelation2,
        ISNULL(con.EmContactMobile2, '')                    AS EmContactMobile2,
        ISNULL(con.EmContactPhone2, '')                     AS EmContactPhone2,
        ISNULL(con.EmContactEmai2, '')                      AS EmContactEmai2,

        -- �� Highest Education (DECLARE variable
        @HighestExamTitle                                   AS HighestExamTitle,
        @HighestInstitute                                   AS HighestInstitute,
        @HighestBoard                                       AS HighestBoard,
        @HighestGroup                                       AS HighestGroup,
        @HighestResult                                      AS HighestResult,
        @HighestCgpa                                        AS HighestCgpa,
        @HighestScaleOf                                     AS HighestScaleOf,
        @HighestYearOfPassing                               AS HighestYearOfPassing,
        @HighestDuration                                    AS HighestDuration,
        @HighestDurationType                                AS HighestDurationType,
        @HighestAchievement                                 AS HighestAchievement,

        -- �� Photo & Signature ��
        CAST(photo.Photo AS VARBINARY(MAX))                 AS Photo,
        CAST(sign.DigitalSignature AS VARBINARY(MAX))       AS DigitalSignature

    FROM HRM_EmployeeOfficialInfo offi
    LEFT JOIN HRM_Employee emp                    ON offi.EmployeeID        = emp.EmployeeID
    LEFT JOIN HRM_EmployeeContactInfo con         ON offi.EmployeeID        = con.EmployeeID
    LEFT JOIN HRM_Def_Relationship re1            ON con.EmContactRelation1 = re1.RelationshipCode
    LEFT JOIN HRM_Def_Relationship re2            ON con.EmContactRelation2 = re2.RelationshipCode
    LEFT JOIN HRM_Employee AS HOD                 ON offi.HOD               = HOD.EmployeeID
    LEFT JOIN HRM_Employee AS Supervisor          ON offi.ReportingTo       = Supervisor.EmployeeID
    LEFT JOIN HRM_Def_Sex sex                     ON emp.SexCode            = sex.SexCode
    LEFT JOIN HRM_Def_BloodGroup bg               ON emp.BloodGroupCode     = bg.BloodGroupCode
    LEFT JOIN HRM_Def_Nationality nat             ON emp.NationalityCode    = nat.NationalityCode
    LEFT JOIN HRM_Def_Religion rel                ON emp.ReligionCode       = rel.ReligionCode
    LEFT JOIN HRM_Def_MaritalStatus ms            ON emp.MaritalStatusCode  = ms.MaritalStatusCode
    LEFT JOIN HRM_EmployeeAdditionalInfo add_info ON emp.EmployeeID         = add_info.EmployeeID
    LEFT JOIN Core_Branch cb                      ON offi.BranchCode        = cb.BranchCode
    LEFT JOIN HRM_Def_Division div                ON offi.DivisionCode      = div.DivisionCode
    LEFT JOIN HRM_Def_Designation desi            ON offi.DesignationCode   = desi.DesignationCode
    LEFT JOIN HRM_Def_Department dept             ON offi.DepartmentCode    = dept.DepartmentCode
    LEFT JOIN HRM_Def_EmpType et                  ON offi.EmpTypeCode       = et.EmpTypeCode
    LEFT JOIN HRM_Def_Grade grade                 ON offi.GradeCode         = grade.GradeCode
    LEFT JOIN HRM_EIS_Def_EmploymentNature en     ON offi.EmploymentNatureId= en.EmploymentNatureId
    LEFT JOIN HRM_ATD_Shift se                    ON offi.ShiftCode         = se.ShiftCode
    LEFT JOIN HRM_EmployeePhoto photo             ON emp.EmployeeID         = photo.EmployeeID
    LEFT JOIN HRM_EmpDigitalSignature sign        ON emp.EmployeeID         = sign.EmployeeID
    LEFT JOIN Core_Company com                    ON offi.CompanyCode       = com.CompanyCode
    LEFT JOIN HRM_Separation sep                  ON offi.EmployeeID        = sep.EmployeeID
    LEFT JOIN HRM_Def_EmployeeStatus es           ON offi.EmployeeStatus    = es.EmployeeStatusId

    WHERE offi.EmployeeID = @EmployeeCode;

END
GO
