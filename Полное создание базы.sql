/* ============================================================
   AirportScheduleDB — ПОЛНОЕ СОЗДАНИЕ БАЗЫ С НУЛЯ.
   Включает основной набор таблиц, сервисные таблицы ролей,
   модерации и журнала изменений, представление расписания
   (с фильтром архива) и демо-данные.

   Назначение: перенос базы на другой ПК — выполняется один
   раз на целевой машине, всё создаётся за один прогон.

   ВНИМАНИЕ: если база AirportScheduleDB уже существует на
   этом сервере, она будет удалена (DROP DATABASE) и создана
   заново пустой, а затем заполнена демо-данными.
   ============================================================ */

USE master;
GO

IF DB_ID(N'AirportScheduleDB') IS NOT NULL
    DROP DATABASE AirportScheduleDB;
GO

CREATE DATABASE AirportScheduleDB;
GO

USE AirportScheduleDB;
GO

/* ============================================================
   1. Основные таблицы
   ============================================================ */

CREATE TABLE dbo.Airline (
    AirlineID    int IDENTITY(1,1) NOT NULL,
    IATACode     char(2)           NOT NULL,
    Name         nvarchar(150)     NOT NULL,
    Country      nvarchar(100)     NOT NULL,
    ContactPhone nvarchar(30)      NULL,
    Email        nvarchar(100)     NULL,
    CONSTRAINT PK_Airline PRIMARY KEY CLUSTERED (AirlineID),
    CONSTRAINT UQ_Airline_IATACode UNIQUE (IATACode)
);
GO

CREATE TABLE dbo.Airport (
    AirportID int IDENTITY(1,1) NOT NULL,
    IATACode  char(3)           NOT NULL,
    ICAOCode  char(4)           NULL,
    Name      nvarchar(150)     NOT NULL,
    City      nvarchar(100)     NOT NULL,
    Country   nvarchar(100)     NOT NULL,
    TimeZone  nvarchar(50)      NULL,
    CONSTRAINT PK_Airport PRIMARY KEY CLUSTERED (AirportID),
    CONSTRAINT UQ_Airport_IATACode UNIQUE (IATACode)
);
GO

CREATE UNIQUE INDEX UX_Airport_ICAOCode ON dbo.Airport (ICAOCode)
    WHERE ICAOCode IS NOT NULL;
GO

CREATE TABLE dbo.AircraftType (
    AircraftTypeID int IDENTITY(1,1) NOT NULL,
    Model          nvarchar(100)     NOT NULL,
    Manufacturer   nvarchar(100)     NOT NULL,
    SeatsEconomy   int               NOT NULL,
    SeatsBusiness  int               NOT NULL,
    MaxRangeKm     int               NULL,
    CONSTRAINT PK_AircraftType PRIMARY KEY CLUSTERED (AircraftTypeID),
    CONSTRAINT CK_AircraftType_Seats CHECK (SeatsEconomy >= 0 AND SeatsBusiness >= 0)
);
GO

CREATE TABLE dbo.Aircraft (
    AircraftID      int IDENTITY(1,1) NOT NULL,
    RegistrationNo  nvarchar(20)      NOT NULL,
    AircraftTypeID  int               NOT NULL,
    AirlineID       int               NOT NULL,
    ManufactureYear int               NULL,
    Status          nvarchar(30)      NOT NULL,
    CONSTRAINT PK_Aircraft PRIMARY KEY CLUSTERED (AircraftID),
    CONSTRAINT UQ_Aircraft_RegistrationNo UNIQUE (RegistrationNo),
    CONSTRAINT FK_Aircraft_AircraftType FOREIGN KEY (AircraftTypeID)
        REFERENCES dbo.AircraftType (AircraftTypeID),
    CONSTRAINT FK_Aircraft_Airline FOREIGN KEY (AirlineID)
        REFERENCES dbo.Airline (AirlineID),
    CONSTRAINT CK_Aircraft_Year CHECK (ManufactureYear IS NULL
                                       OR ManufactureYear BETWEEN 1950 AND 2100)
);
GO

/* Рейс: колонка IsArchived создаётся сразу (в старой схеме
   добавлялась отдельным ALTER, теперь входит в таблицу). */
CREATE TABLE dbo.Flight (
    FlightID           int IDENTITY(1,1) NOT NULL,
    FlightNumber       nvarchar(10)      NOT NULL,
    AirlineID          int               NOT NULL,
    AircraftID         int               NULL,
    DepartureAirportID int               NOT NULL,
    ArrivalAirportID   int               NOT NULL,
    DepartureTime      datetime          NOT NULL,
    ArrivalTime        datetime          NOT NULL,
    Status             nvarchar(30)      NOT NULL,
    GateNumber         nvarchar(10)      NULL,
    IsArchived         bit               NOT NULL CONSTRAINT DF_Flight_IsArchived DEFAULT (0),
    CONSTRAINT PK_Flight PRIMARY KEY CLUSTERED (FlightID),
    CONSTRAINT FK_Flight_Airline FOREIGN KEY (AirlineID)
        REFERENCES dbo.Airline (AirlineID),
    CONSTRAINT FK_Flight_Aircraft FOREIGN KEY (AircraftID)
        REFERENCES dbo.Aircraft (AircraftID),
    CONSTRAINT FK_Flight_DepAirport FOREIGN KEY (DepartureAirportID)
        REFERENCES dbo.Airport (AirportID),
    CONSTRAINT FK_Flight_ArrAirport FOREIGN KEY (ArrivalAirportID)
        REFERENCES dbo.Airport (AirportID),
    CONSTRAINT CK_Flight_Time CHECK (ArrivalTime > DepartureTime),
    CONSTRAINT CK_Flight_Airports CHECK (DepartureAirportID <> ArrivalAirportID),
    CONSTRAINT CK_Flight_Status CHECK (Status IN (N'По расписанию', N'Задержан',
                                                  N'Отменён', N'Посадка', N'Выполнен'))
);
GO

CREATE TABLE dbo.Passenger (
    PassengerID    int IDENTITY(1,1) NOT NULL,
    LastName       nvarchar(100)     NOT NULL,
    FirstName      nvarchar(100)     NOT NULL,
    MiddleName     nvarchar(100)     NULL,
    PassportSeries nvarchar(10)      NULL,
    PassportNumber nvarchar(20)      NOT NULL,
    BirthDate      date              NULL,
    Phone          nvarchar(30)      NULL,
    Email          nvarchar(100)     NULL,
    CONSTRAINT PK_Passenger PRIMARY KEY CLUSTERED (PassengerID)
);
GO

CREATE TABLE dbo.Ticket (
    TicketID     int IDENTITY(1,1) NOT NULL,
    TicketNumber nvarchar(20)      NOT NULL,
    FlightID     int               NOT NULL,
    PassengerID  int               NOT NULL,
    SeatNumber   nvarchar(5)       NULL,
    Class        nvarchar(20)      NOT NULL,
    Price        decimal(10,2)     NOT NULL,
    PurchaseDate datetime          NOT NULL,
    Status       nvarchar(20)      NOT NULL,
    CONSTRAINT PK_Ticket PRIMARY KEY CLUSTERED (TicketID),
    CONSTRAINT UQ_Ticket_TicketNumber UNIQUE (TicketNumber),
    CONSTRAINT FK_Ticket_Flight FOREIGN KEY (FlightID)
        REFERENCES dbo.Flight (FlightID),
    CONSTRAINT FK_Ticket_Passenger FOREIGN KEY (PassengerID)
        REFERENCES dbo.Passenger (PassengerID),
    CONSTRAINT CK_Ticket_Price CHECK (Price > 0),
    CONSTRAINT CK_Ticket_Class CHECK (Class IN (N'Эконом', N'Бизнес', N'Первый')),
    CONSTRAINT CK_Ticket_Status CHECK (Status IN (N'Оплачен', N'Зарегистрирован', N'Возвращён'))
);
GO

/* место на рейсе не повторяется у действующих билетов */
CREATE UNIQUE INDEX UX_Ticket_FlightSeat ON dbo.Ticket (FlightID, SeatNumber)
    WHERE SeatNumber IS NOT NULL;
GO

/* ============================================================
   2. Сервисные таблицы: роли, учётные записи, модерация, журнал
   ============================================================ */

CREATE TABLE dbo.AppRole (
    RoleID int IDENTITY(1,1) NOT NULL,
    Code   nvarchar(20)      NOT NULL,
    Name   nvarchar(100)     NOT NULL,
    CONSTRAINT PK_AppRole PRIMARY KEY CLUSTERED (RoleID),
    CONSTRAINT UQ_AppRole_Code UNIQUE (Code)
);
GO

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
GO

/* Полиморфная ссылка на сущность (пока только Flight) —
   EntityID без внешнего ключа намеренно. */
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
GO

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
GO

/* ============================================================
   3. Индексы
   ============================================================ */

CREATE INDEX IX_Flight_AirlineID          ON dbo.Flight (AirlineID);
CREATE INDEX IX_Flight_AircraftID         ON dbo.Flight (AircraftID);
CREATE INDEX IX_Flight_DepartureAirportID ON dbo.Flight (DepartureAirportID);
CREATE INDEX IX_Flight_ArrivalAirportID   ON dbo.Flight (ArrivalAirportID);
CREATE INDEX IX_Flight_DepartureTime      ON dbo.Flight (DepartureTime);
CREATE INDEX IX_Ticket_FlightID           ON dbo.Ticket (FlightID);
CREATE INDEX IX_Ticket_PassengerID        ON dbo.Ticket (PassengerID);
CREATE INDEX IX_Aircraft_AirlineID        ON dbo.Aircraft (AirlineID);
CREATE INDEX IX_Aircraft_AircraftTypeID   ON dbo.Aircraft (AircraftTypeID);
CREATE INDEX IX_ChangeRequest_Status      ON dbo.ChangeRequest (Status);
CREATE INDEX IX_ChangeLog_CreatedAt       ON dbo.ChangeLog (CreatedAt DESC);
GO

/* ============================================================
   4. Представление расписания (архивированные рейсы не видны)
   ============================================================ */

CREATE VIEW dbo.vw_FlightSchedule AS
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

/* ============================================================
   5. Демо-данные
   ============================================================ */

INSERT INTO dbo.Airline (IATACode, Name, Country, ContactPhone, Email) VALUES
    ('SU', N'Аэрофлот',        N'Россия', '+7 495 223-55-55', 'info@aeroflot.ru'),
    ('U6', N'Победа',          N'Россия', '+7 800 200-60-00', 'info@pobeda.aero'),
    ('S7', N'S7 Airlines',     N'Россия', '+7 495 720-75-75', 'info@s7.ru');
GO

INSERT INTO dbo.Airport (IATACode, ICAOCode, Name, City, Country, TimeZone) VALUES
    ('SVO', 'UUEE', N'Шереметьево',      N'Москва',      N'Россия', 'UTC+3'),
    ('LED', 'ULLI', N'Пулково',          N'Санкт-Петербург', N'Россия', 'UTC+3'),
    ('DME', 'UUDD', N'Домодедово',       N'Москва',      N'Россия', 'UTC+3'),
    ('KZN', 'UWKD', N'Казань',           N'Казань',      N'Россия', 'UTC+3'),
    ('KRR', 'URKK', N'Пашковский',       N'Краснодар',   N'Россия', 'UTC+3'),
    ('AER', 'URSS', N'Адлер',            N'Сочи',        N'Россия', 'UTC+3');
GO

INSERT INTO dbo.AircraftType (Model, Manufacturer, SeatsEconomy, SeatsBusiness, MaxRangeKm) VALUES
    (N'Boeing 737-800', N'Boeing',   158, 12, 5400),
    (N'Airbus A320',    N'Airbus',   150, 12, 6100),
    (N'Superjet 100',   N'ГСС',      87,  8,  3050);
GO

INSERT INTO dbo.Aircraft (RegistrationNo, AircraftTypeID, AirlineID, ManufactureYear, Status) VALUES
    (N'RA-73111', 1, 1, 2015, N'В эксплуатации'),
    (N'RA-73112', 2, 1, 2017, N'В эксплуатации'),
    (N'RA-89001', 3, 1, 2014, N'В эксплуатации'),
    (N'RA-73200', 2, 2, 2018, N'В эксплуатации'),
    (N'RA-73300', 2, 3, 2019, N'В эксплуатации');
GO

INSERT INTO dbo.Passenger (LastName, FirstName, MiddleName, PassportSeries, PassportNumber, BirthDate, Phone, Email) VALUES
    (N'Иванов',   N'Иван',    N'Иванович',  '4510', '123456', '1985-03-14', '+7 916 100-20-30', 'ivanov@mail.ru'),
    (N'Петров',   N'Пётр',    N'Сергеевич', '4511', '654321', '1990-07-02', '+7 916 200-30-40', 'petrov@mail.ru'),
    (N'Сидорова', N'Анна',    N'Павловна',  '4512', '112233', '1995-11-21', '+7 916 300-40-50', 'sidorova@mail.ru'),
    (N'Кузнецов', N'Алексей', N'Игоревич',  '4513', '445566', '1978-01-09', '+7 916 400-50-60', 'kuznetsov@mail.ru'),
    (N'Смирнова', N'Мария',   N'Андреевна', '4514', '778899', '2000-05-30', '+7 916 500-60-70', 'smirnova@mail.ru');
GO

INSERT INTO dbo.Flight (FlightNumber, AirlineID, AircraftID, DepartureAirportID,
                        ArrivalAirportID, DepartureTime, ArrivalTime, Status, GateNumber) VALUES
    (N'SU1234', 1, 1, 1, 2, '2026-05-12 08:30', '2026-05-12 10:05', N'По расписанию', N'A3'),
    (N'SU1235', 1, 2, 2, 1, '2026-05-12 11:00', '2026-05-12 12:35', N'По расписанию', N'A4'),
    (N'U6789',  2, 4, 2, 3, '2026-05-12 11:15', '2026-05-12 13:40', N'Задержан',      N'B1'),
    (N'U6790',  2, 4, 3, 2, '2026-05-12 15:20', '2026-05-12 17:45', N'По расписанию', N'B2'),
    (N'SU1276', 1, 2, 1, 4, '2026-05-12 15:00', '2026-05-12 17:20', N'Отменён',       N'A1'),
    (N'S71234', 3, 5, 3, 5, '2026-05-12 18:40', '2026-05-12 20:55', N'По расписанию', N'C1'),
    (N'S71235', 3, 5, 5, 3, '2026-05-13 07:10', '2026-05-13 09:25', N'По расписанию', N'C2'),
    (N'SU1238', 1, 3, 1, 6, '2026-05-13 09:45', '2026-05-13 12:30', N'Посадка',       N'A5');
GO

INSERT INTO dbo.Ticket (TicketNumber, FlightID, PassengerID, SeatNumber, Class, Price, PurchaseDate, Status) VALUES
    ('TK-000001', 1, 1, N'12A', N'Эконом', 5450.00, '2026-04-20 10:12', N'Оплачен'),
    ('TK-000002', 1, 2, N'12B', N'Эконом', 5450.00, '2026-04-21 15:40', N'Оплачен'),
    ('TK-000003', 2, 3, N'1A',  N'Бизнес', 18900.00, '2026-04-22 09:05', N'Зарегистрирован');
GO

/* ---------- 6. Роли и учётные записи ----------
   Пароли (SHA-256): kassa123, admin123, ceo123.
   После первого входа пароли стоит поменять в dbo.AppUser
   (сгенерировать новый хэш можно функцией AuthService.Sha256
   в приложении).                                     */

INSERT INTO dbo.AppRole (Code, Name) VALUES
    (N'Worker', N'Работник кассы'),
    (N'Admin',  N'Администратор'),
    (N'CEO',    N'Генеральный директор');
GO

INSERT INTO dbo.AppUser (Login, PasswordHash, FullName, RoleID) VALUES
    (N'kassa', N'69737ac8dcd4ac60585d1c27ad920cba97e8dcffc25085b681f1487a1981e2c8',
     N'Работник кассы',        (SELECT RoleID FROM dbo.AppRole WHERE Code = N'Worker')),
    (N'admin', N'240be518fabd2724ddb6f04eeb1da5967448d7e831c08c8fa822809f74c720a9',
     N'Администратор аэропорта', (SELECT RoleID FROM dbo.AppRole WHERE Code = N'Admin')),
    (N'ceo',   N'36ca949d1f95aff0c68dbca6dffa4386de2366ca367854294c6377432bca85f0',
     N'Генеральный директор',  (SELECT RoleID FROM dbo.AppRole WHERE Code = N'CEO'));
GO

PRINT N'База AirportScheduleDB полностью создана: таблицы, связи, представление, роли и пользователи.';
GO
