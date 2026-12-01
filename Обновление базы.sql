/* ============================================================
   AirportScheduleDB — обновление: авторизация, роли, модерация,
   архивирование и журнал изменений.
   Выполнять ПОСЛЕ основного скрипта создания базы.
   Скрипт можно запускать повторно: существующие объекты не пересоздаются.
   ============================================================ */

USE AirportScheduleDB;
GO

/* ---------- 1. Роли пользователей ---------- */
IF OBJECT_ID(N'dbo.AppRole', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AppRole (
        RoleID int IDENTITY(1,1) NOT NULL,
        Code   nvarchar(20)      NOT NULL,
        Name   nvarchar(100)     NOT NULL,
        CONSTRAINT PK_AppRole PRIMARY KEY CLUSTERED (RoleID),
        CONSTRAINT UQ_AppRole_Code UNIQUE (Code)
    );
END
GO

/* ---------- 2. Учётные записи (пароль хранится как SHA-256) ---------- */
IF OBJECT_ID(N'dbo.AppUser', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.AppUser (
        UserID       int IDENTITY(1,1) NOT NULL,
        Login        nvarchar(50)      NOT NULL,
        PasswordHash char(64)          NOT NULL,
        FullName     nvarchar(150)     NOT NULL,
        RoleID       int               NOT NULL,
        IsActive     bit               NOT NULL CONSTRAINT DF_AppUser_IsActive DEFAULT (1),
        CONSTRAINT PK_AppUser PRIMARY KEY CLUSTERED (UserID),
        CONSTRAINT UQ_AppUser_Login UNIQUE (Login),
        CONSTRAINT FK_AppUser_Role FOREIGN KEY (RoleID) REFERENCES dbo.AppRole (RoleID)
    );
END
GO

/* ---------- 3. Заявки на изменение/архивирование рейсов ---------- */
IF OBJECT_ID(N'dbo.ChangeRequest', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChangeRequest (
        RequestID       int IDENTITY(1,1) NOT NULL,
        EntityType      nvarchar(20)      NOT NULL,
        EntityID        int               NULL,
        ActionType      nvarchar(20)      NOT NULL,
        Payload         nvarchar(max)     NOT NULL,
        CreatedByUserID int               NULL,
        CreatedByName   nvarchar(150)     NOT NULL,
        CreatedAt       datetime          NOT NULL,
        Status          nvarchar(20)      NOT NULL,
        ReviewerName    nvarchar(150)     NULL,
        ReviewedAt      datetime          NULL,
        ReviewComment   nvarchar(300)     NULL,
        CONSTRAINT PK_ChangeRequest PRIMARY KEY CLUSTERED (RequestID),
        CONSTRAINT CK_ChangeRequest_EntityType CHECK (EntityType IN (N'Flight')),
        CONSTRAINT CK_ChangeRequest_Action CHECK (ActionType IN (N'Изменение', N'Архив')),
        CONSTRAINT CK_ChangeRequest_Status CHECK (Status IN (N'На рассмотрении', N'Одобрено', N'Отклонено'))
    );
END
GO

/* ---------- 4. Журнал изменений (видят администратор и CEO) ---------- */
IF OBJECT_ID(N'dbo.ChangeLog', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ChangeLog (
        LogID           int IDENTITY(1,1) NOT NULL,
        CreatedAt       datetime      NOT NULL,
        PerformedByName nvarchar(150) NOT NULL,
        Action          nvarchar(50)  NOT NULL,
        EntityType      nvarchar(30)  NOT NULL,
        EntityID        int           NULL,
        Details         nvarchar(max) NOT NULL,
        CONSTRAINT PK_ChangeLog PRIMARY KEY CLUSTERED (LogID)
    );
END
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ChangeRequest_Status'
               AND object_id = OBJECT_ID(N'dbo.ChangeRequest'))
    CREATE INDEX IX_ChangeRequest_Status ON dbo.ChangeRequest (Status);
GO

IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_ChangeLog_CreatedAt'
               AND object_id = OBJECT_ID(N'dbo.ChangeLog'))
    CREATE INDEX IX_ChangeLog_CreatedAt ON dbo.ChangeLog (CreatedAt DESC);
GO

/* ---------- 5. Признак архивирования рейса ---------- */
IF COL_LENGTH(N'dbo.Flight', N'IsArchived') IS NULL
BEGIN
    ALTER TABLE dbo.Flight
        ADD IsArchived bit NOT NULL CONSTRAINT DF_Flight_IsArchived DEFAULT (0);
END
GO

/* ---------- 6. Представление расписания: архив в список не попадает ---------- */
ALTER VIEW dbo.vw_FlightSchedule AS
SELECT  f.FlightID,
        f.FlightNumber,
        al.Name                          AS AirlineName,
        dep.IATACode                     AS DepartureCode,
        dep.City                         AS DepartureCity,
        arr.IATACode                     AS ArrivalCode,
        arr.City                         AS ArrivalCity,
        f.DepartureTime,
        f.ArrivalTime,
        DATEDIFF(minute, f.DepartureTime, f.ArrivalTime) AS DurationMin,
        ac.RegistrationNo                AS AircraftReg,
        at.Model                         AS AircraftModel,
        f.Status,
        f.GateNumber
FROM        dbo.Flight       AS f
JOIN        dbo.Airline      AS al  ON al.AirlineID      = f.AirlineID
JOIN        dbo.Airport      AS dep ON dep.AirportID     = f.DepartureAirportID
JOIN        dbo.Airport      AS arr ON arr.AirportID     = f.ArrivalAirportID
LEFT JOIN   dbo.Aircraft     AS ac  ON ac.AircraftID     = f.AircraftID
LEFT JOIN   dbo.AircraftType AS at  ON at.AircraftTypeID = ac.AircraftTypeID
WHERE       f.IsArchived = 0;
GO

/* ---------- 7. Роли и учётные записи ----------
   Пароли (SHA-256): kassa123, admin123, ceo123.
   После первого входа пароли стоит поменять в dbo.AppUser (сгенерировать
   новый хэш можно функцией AuthService.Sha256 в приложении).            */
IF NOT EXISTS (SELECT 1 FROM dbo.AppRole WHERE Code = N'Worker')
    INSERT INTO dbo.AppRole (Code, Name) VALUES (N'Worker', N'Работник кассы');
IF NOT EXISTS (SELECT 1 FROM dbo.AppRole WHERE Code = N'Admin')
    INSERT INTO dbo.AppRole (Code, Name) VALUES (N'Admin', N'Администратор');
IF NOT EXISTS (SELECT 1 FROM dbo.AppRole WHERE Code = N'CEO')
    INSERT INTO dbo.AppRole (Code, Name) VALUES (N'CEO', N'Генеральный директор');
GO

IF NOT EXISTS (SELECT 1 FROM dbo.AppUser WHERE Login = N'kassa')
    INSERT INTO dbo.AppUser (Login, PasswordHash, FullName, RoleID)
    SELECT N'kassa', N'69737ac8dcd4ac60585d1c27ad920cba97e8dcffc25085b681f1487a1981e2c8',
           N'Работник кассы', RoleID FROM dbo.AppRole WHERE Code = N'Worker';
IF NOT EXISTS (SELECT 1 FROM dbo.AppUser WHERE Login = N'admin')
    INSERT INTO dbo.AppUser (Login, PasswordHash, FullName, RoleID)
    SELECT N'admin', N'240be518fabd2724ddb6f04eeb1da5967448d7e831c08c8fa822809f74c720a9',
           N'Администратор аэропорта', RoleID FROM dbo.AppRole WHERE Code = N'Admin';
IF NOT EXISTS (SELECT 1 FROM dbo.AppUser WHERE Login = N'ceo')
    INSERT INTO dbo.AppUser (Login, PasswordHash, FullName, RoleID)
    SELECT N'ceo', N'36ca949d1f95aff0c68dbca6dffa4386de2366ca367854294c6377432bca85f0',
           N'Генеральный директор', RoleID FROM dbo.AppRole WHERE Code = N'CEO';
GO

PRINT N'Обновление AirportScheduleDB завершено: роли, пользователи, заявки, журнал, архив.';
GO
