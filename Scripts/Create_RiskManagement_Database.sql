-- =============================================
-- Financial Risk Management Database Schema
-- Created: 2026-01-31
-- Description: Comprehensive risk management database for financial institutions
-- =============================================

USE master;
GO

-- Create Database
IF NOT EXISTS (SELECT name FROM sys.databases WHERE name = 'RiskManagementDB')
BEGIN
    CREATE DATABASE RiskManagementDB
    ON (
        NAME = 'RiskManagementDB_Data',
        FILENAME = 'C:\Data\RiskManagementDB_Data.mdf',
        SIZE = 5GB,
        MAXSIZE = 100GB,
        FILEGROWTH = 512MB
    )
    LOG ON (
        NAME = 'RiskManagementDB_Log',
        FILENAME = 'C:\Data\RiskManagementDB_Log.ldf',
        SIZE = 1GB,
        MAXSIZE = 10GB,
        FILEGROWTH = 256MB
    );
END
GO

USE RiskManagementDB;
GO

-- =============================================
-- REFERENCE DATA TABLES
-- =============================================

-- Instruments Master
CREATE TABLE ref.Instruments (
    InstrumentID BIGINT IDENTITY(1,1) PRIMARY KEY,
    InstrumentCode NVARCHAR(50) NOT NULL UNIQUE,
    ISIN NVARCHAR(12),
    CUSIP NVARCHAR(9),
    Bloomberg_ID NVARCHAR(50),
    Reuters_RIC NVARCHAR(50),
    InstrumentName NVARCHAR(255) NOT NULL,
    InstrumentType NVARCHAR(50) NOT NULL, -- EQUITY, BOND, DERIVATIVE, FX, COMMODITY
    AssetClass NVARCHAR(50) NOT NULL,
    Currency NCHAR(3) NOT NULL,
    Country NCHAR(2),
    Sector NVARCHAR(100),
    Industry NVARCHAR(100),
    IssuerID BIGINT,
    MaturityDate DATE,
    CouponRate DECIMAL(10,6),
    FaceValue DECIMAL(18,4),
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    ModifiedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_Instruments_Type_Currency (InstrumentType, Currency),
    INDEX IX_Instruments_AssetClass (AssetClass),
    INDEX IX_Instruments_ISIN (ISIN)
);

-- Counterparties
CREATE TABLE ref.Counterparties (
    CounterpartyID BIGINT IDENTITY(1,1) PRIMARY KEY,
    CounterpartyCode NVARCHAR(50) NOT NULL UNIQUE,
    CounterpartyName NVARCHAR(255) NOT NULL,
    LEI NVARCHAR(20), -- Legal Entity Identifier
    CounterpartyType NVARCHAR(50) NOT NULL, -- BANK, BROKER, CORPORATE, SOVEREIGN
    Country NCHAR(2) NOT NULL,
    Sector NVARCHAR(100),
    ParentCounterpartyID BIGINT,
    CreditRating NVARCHAR(10),
    RatingAgency NVARCHAR(50),
    RatingDate DATE,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    ModifiedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (ParentCounterpartyID) REFERENCES ref.Counterparties(CounterpartyID),
    INDEX IX_Counterparties_Type (CounterpartyType),
    INDEX IX_Counterparties_Rating (CreditRating)
);

-- Risk Factors
CREATE TABLE ref.RiskFactors (
    RiskFactorID BIGINT IDENTITY(1,1) PRIMARY KEY,
    RiskFactorCode NVARCHAR(50) NOT NULL UNIQUE,
    RiskFactorName NVARCHAR(255) NOT NULL,
    RiskFactorType NVARCHAR(50) NOT NULL, -- INTEREST_RATE, FX_RATE, EQUITY_PRICE, CREDIT_SPREAD, COMMODITY_PRICE
    Currency NCHAR(3),
    Tenor NVARCHAR(20),
    UnderlyingAsset NVARCHAR(100),
    DataSource NVARCHAR(100),
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_RiskFactors_Type (RiskFactorType),
    INDEX IX_RiskFactors_Currency (Currency)
);

-- =============================================
-- MARKET DATA TABLES
-- =============================================

-- Market Data Prices
CREATE TABLE market.Prices (
    PriceID BIGINT IDENTITY(1,1) PRIMARY KEY,
    InstrumentID BIGINT NOT NULL,
    PriceDate DATE NOT NULL,
    PriceTime TIME,
    BidPrice DECIMAL(18,8),
    AskPrice DECIMAL(18,8),
    MidPrice DECIMAL(18,8),
    LastPrice DECIMAL(18,8),
    Volume BIGINT,
    DataSource NVARCHAR(50) NOT NULL,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (InstrumentID) REFERENCES ref.Instruments(InstrumentID),
    INDEX IX_Prices_Instrument_Date (InstrumentID, PriceDate),
    INDEX IX_Prices_Date (PriceDate)
);

-- Interest Rate Curves
CREATE TABLE market.InterestRateCurves (
    CurveID BIGINT IDENTITY(1,1) PRIMARY KEY,
    CurveName NVARCHAR(100) NOT NULL,
    Currency NCHAR(3) NOT NULL,
    CurveDate DATE NOT NULL,
    Tenor NVARCHAR(20) NOT NULL,
    Rate DECIMAL(10,6) NOT NULL,
    RateType NVARCHAR(50) NOT NULL, -- ZERO, FORWARD, DISCOUNT
    DataSource NVARCHAR(50) NOT NULL,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_InterestRateCurves_Currency_Date (Currency, CurveDate),
    INDEX IX_InterestRateCurves_Curve_Tenor (CurveName, Tenor)
);

-- FX Rates
CREATE TABLE market.FXRates (
    FXRateID BIGINT IDENTITY(1,1) PRIMARY KEY,
    BaseCurrency NCHAR(3) NOT NULL,
    QuoteCurrency NCHAR(3) NOT NULL,
    RateDate DATE NOT NULL,
    SpotRate DECIMAL(18,8) NOT NULL,
    BidRate DECIMAL(18,8),
    AskRate DECIMAL(18,8),
    DataSource NVARCHAR(50) NOT NULL,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_FXRates_Currencies_Date (BaseCurrency, QuoteCurrency, RateDate),
    INDEX IX_FXRates_Date (RateDate)
);

-- Volatility Surfaces
CREATE TABLE market.VolatilitySurfaces (
    VolatilityID BIGINT IDENTITY(1,1) PRIMARY KEY,
    InstrumentID BIGINT NOT NULL,
    VolatilityDate DATE NOT NULL,
    Strike DECIMAL(18,8),
    Tenor NVARCHAR(20) NOT NULL,
    ImpliedVolatility DECIMAL(10,6) NOT NULL,
    VolatilityType NVARCHAR(50) NOT NULL, -- IMPLIED, HISTORICAL
    DataSource NVARCHAR(50) NOT NULL,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (InstrumentID) REFERENCES ref.Instruments(InstrumentID),
    INDEX IX_VolatilitySurfaces_Instrument_Date (InstrumentID, VolatilityDate),
    INDEX IX_VolatilitySurfaces_Strike_Tenor (Strike, Tenor)
);

-- =============================================
-- TRADING POSITIONS TABLES
-- =============================================

-- Trading Positions
CREATE TABLE trading.Positions (
    PositionID BIGINT IDENTITY(1,1) PRIMARY KEY,
    PositionDate DATE NOT NULL,
    BookID NVARCHAR(50) NOT NULL,
    TraderID NVARCHAR(50),
    InstrumentID BIGINT NOT NULL,
    CounterpartyID BIGINT,
    Quantity DECIMAL(18,4) NOT NULL,
    Price DECIMAL(18,8),
    MarketValue DECIMAL(18,4),
    AccruedInterest DECIMAL(18,4),
    Currency NCHAR(3) NOT NULL,
    PositionType NVARCHAR(20) NOT NULL, -- LONG, SHORT
    TradeDate DATE,
    SettlementDate DATE,
    MaturityDate DATE,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    ModifiedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (InstrumentID) REFERENCES ref.Instruments(InstrumentID),
    FOREIGN KEY (CounterpartyID) REFERENCES ref.Counterparties(CounterpartyID),
    INDEX IX_Positions_Date_Book (PositionDate, BookID),
    INDEX IX_Positions_Instrument (InstrumentID),
    INDEX IX_Positions_Counterparty (CounterpartyID)
);

-- Position Sensitivities (Greeks)
CREATE TABLE trading.PositionSensitivities (
    SensitivityID BIGINT IDENTITY(1,1) PRIMARY KEY,
    PositionID BIGINT NOT NULL,
    RiskFactorID BIGINT NOT NULL,
    SensitivityType NVARCHAR(50) NOT NULL, -- DELTA, GAMMA, VEGA, THETA, RHO, DV01
    SensitivityValue DECIMAL(18,8) NOT NULL,
    CalculationDate DATE NOT NULL,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (PositionID) REFERENCES trading.Positions(PositionID),
    FOREIGN KEY (RiskFactorID) REFERENCES ref.RiskFactors(RiskFactorID),
    INDEX IX_PositionSensitivities_Position_Factor (PositionID, RiskFactorID),
    INDEX IX_PositionSensitivities_Date (CalculationDate)
);

-- =============================================
-- RISK METRICS TABLES
-- =============================================

-- Market Risk Metrics
CREATE TABLE risk.MarketRiskMetrics (
    MetricID BIGINT IDENTITY(1,1) PRIMARY KEY,
    CalculationDate DATE NOT NULL,
    BookID NVARCHAR(50) NOT NULL,
    RiskMeasure NVARCHAR(50) NOT NULL, -- VAR, EXPECTED_SHORTFALL, STRESSED_VAR
    ConfidenceLevel DECIMAL(5,4) NOT NULL,
    HoldingPeriod INT NOT NULL,
    RiskValue DECIMAL(18,4) NOT NULL,
    Currency NCHAR(3) NOT NULL,
    ModelType NVARCHAR(50) NOT NULL, -- HISTORICAL, MONTE_CARLO, PARAMETRIC
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_MarketRiskMetrics_Date_Book (CalculationDate, BookID),
    INDEX IX_MarketRiskMetrics_Measure (RiskMeasure)
);

-- Credit Risk Metrics
CREATE TABLE risk.CreditRiskMetrics (
    MetricID BIGINT IDENTITY(1,1) PRIMARY KEY,
    CalculationDate DATE NOT NULL,
    CounterpartyID BIGINT NOT NULL,
    ExposureType NVARCHAR(50) NOT NULL, -- EAD, PFE, EPE, CVA
    ExposureValue DECIMAL(18,4) NOT NULL,
    ProbabilityOfDefault DECIMAL(10,8),
    LossGivenDefault DECIMAL(10,8),
    ExpectedLoss DECIMAL(18,4),
    UnexpectedLoss DECIMAL(18,4),
    Currency NCHAR(3) NOT NULL,
    TimeHorizon INT, -- Days
    ConfidenceLevel DECIMAL(5,4),
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (CounterpartyID) REFERENCES ref.Counterparties(CounterpartyID),
    INDEX IX_CreditRiskMetrics_Date_Counterparty (CalculationDate, CounterpartyID),
    INDEX IX_CreditRiskMetrics_ExposureType (ExposureType)
);

-- Liquidity Risk Metrics
CREATE TABLE risk.LiquidityRiskMetrics (
    MetricID BIGINT IDENTITY(1,1) PRIMARY KEY,
    CalculationDate DATE NOT NULL,
    Currency NCHAR(3) NOT NULL,
    MetricType NVARCHAR(50) NOT NULL, -- LCR, NSFR, LIQUIDITY_GAP
    MetricValue DECIMAL(18,4) NOT NULL,
    RequiredValue DECIMAL(18,4),
    Surplus_Deficit DECIMAL(18,4),
    TimeHorizon INT, -- Days
    StressScenario NVARCHAR(100),
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_LiquidityRiskMetrics_Date_Currency (CalculationDate, Currency),
    INDEX IX_LiquidityRiskMetrics_Type (MetricType)
);

-- =============================================
-- REGULATORY REPORTING TABLES
-- =============================================

-- Basel III Capital Requirements
CREATE TABLE regulatory.BaselIII_Capital (
    ReportID BIGINT IDENTITY(1,1) PRIMARY KEY,
    ReportingDate DATE NOT NULL,
    RiskType NVARCHAR(50) NOT NULL, -- CREDIT, MARKET, OPERATIONAL
    RiskWeightedAssets DECIMAL(18,4) NOT NULL,
    CapitalRequirement DECIMAL(18,4) NOT NULL,
    Tier1Capital DECIMAL(18,4),
    Tier2Capital DECIMAL(18,4),
    TotalCapital DECIMAL(18,4),
    CapitalRatio DECIMAL(10,6),
    Currency NCHAR(3) NOT NULL DEFAULT 'USD',
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_BaselIII_Date_RiskType (ReportingDate, RiskType)
);

-- CCAR Stress Test Results
CREATE TABLE regulatory.CCAR_StressResults (
    ResultID BIGINT IDENTITY(1,1) PRIMARY KEY,
    StressTestDate DATE NOT NULL,
    ScenarioName NVARCHAR(100) NOT NULL,
    Quarter INT NOT NULL,
    NetIncome DECIMAL(18,4),
    LoanLosses DECIMAL(18,4),
    Tier1CapitalRatio DECIMAL(10,6),
    LeverageRatio DECIMAL(10,6),
    RiskWeightedAssets DECIMAL(18,4),
    Currency NCHAR(3) NOT NULL DEFAULT 'USD',
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_CCAR_Date_Scenario (StressTestDate, ScenarioName)
);

-- =============================================
-- STRESS TESTING TABLES
-- =============================================

-- Stress Test Scenarios
CREATE TABLE stress.Scenarios (
    ScenarioID BIGINT IDENTITY(1,1) PRIMARY KEY,
    ScenarioName NVARCHAR(100) NOT NULL UNIQUE,
    ScenarioType NVARCHAR(50) NOT NULL, -- HISTORICAL, HYPOTHETICAL, REGULATORY
    Description NVARCHAR(500),
    StartDate DATE NOT NULL,
    EndDate DATE,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    INDEX IX_Scenarios_Type (ScenarioType)
);

-- Stress Test Shocks
CREATE TABLE stress.ScenarioShocks (
    ShockID BIGINT IDENTITY(1,1) PRIMARY KEY,
    ScenarioID BIGINT NOT NULL,
    RiskFactorID BIGINT NOT NULL,
    ShockType NVARCHAR(50) NOT NULL, -- ABSOLUTE, RELATIVE, VOLATILITY
    ShockValue DECIMAL(18,8) NOT NULL,
    ShockUnit NVARCHAR(20), -- BP, PERCENT, ABSOLUTE
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (ScenarioID) REFERENCES stress.Scenarios(ScenarioID),
    FOREIGN KEY (RiskFactorID) REFERENCES ref.RiskFactors(RiskFactorID),
    INDEX IX_ScenarioShocks_Scenario_Factor (ScenarioID, RiskFactorID)
);

-- Stress Test Results
CREATE TABLE stress.StressTestResults (
    ResultID BIGINT IDENTITY(1,1) PRIMARY KEY,
    TestDate DATE NOT NULL,
    ScenarioID BIGINT NOT NULL,
    BookID NVARCHAR(50) NOT NULL,
    BaseValue DECIMAL(18,4) NOT NULL,
    StressedValue DECIMAL(18,4) NOT NULL,
    PnLImpact DECIMAL(18,4) NOT NULL,
    Currency NCHAR(3) NOT NULL,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (ScenarioID) REFERENCES stress.Scenarios(ScenarioID),
    INDEX IX_StressTestResults_Date_Scenario (TestDate, ScenarioID),
    INDEX IX_StressTestResults_Book (BookID)
);

-- =============================================
-- MONITORING AND ALERTING TABLES
-- =============================================

-- Risk Limits
CREATE TABLE monitoring.RiskLimits (
    LimitID BIGINT IDENTITY(1,1) PRIMARY KEY,
    LimitName NVARCHAR(100) NOT NULL,
    BookID NVARCHAR(50),
    CounterpartyID BIGINT,
    RiskMeasure NVARCHAR(50) NOT NULL,
    LimitValue DECIMAL(18,4) NOT NULL,
    WarningThreshold DECIMAL(18,4),
    Currency NCHAR(3) NOT NULL,
    EffectiveDate DATE NOT NULL,
    ExpiryDate DATE,
    IsActive BIT NOT NULL DEFAULT 1,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    ModifiedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (CounterpartyID) REFERENCES ref.Counterparties(CounterpartyID),
    INDEX IX_RiskLimits_Book_Measure (BookID, RiskMeasure),
    INDEX IX_RiskLimits_Counterparty (CounterpartyID)
);

-- Risk Alerts
CREATE TABLE monitoring.RiskAlerts (
    AlertID BIGINT IDENTITY(1,1) PRIMARY KEY,
    AlertDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    LimitID BIGINT NOT NULL,
    AlertType NVARCHAR(50) NOT NULL, -- WARNING, BREACH, CRITICAL
    CurrentValue DECIMAL(18,4) NOT NULL,
    LimitValue DECIMAL(18,4) NOT NULL,
    ExcessAmount DECIMAL(18,4),
    AlertMessage NVARCHAR(500),
    IsAcknowledged BIT NOT NULL DEFAULT 0,
    AcknowledgedBy NVARCHAR(100),
    AcknowledgedDate DATETIME2,
    CreatedDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    FOREIGN KEY (LimitID) REFERENCES monitoring.RiskLimits(LimitID),
    INDEX IX_RiskAlerts_Date_Type (AlertDate, AlertType),
    INDEX IX_RiskAlerts_Limit (LimitID)
);

-- =============================================
-- PROCESSING CONTROL TABLES
-- =============================================

-- Processing Sessions
CREATE TABLE control.ProcessingSessions (
    SessionID BIGINT IDENTITY(1,1) PRIMARY KEY,
    ProcessingDate DATE NOT NULL,
    SessionType NVARCHAR(50) NOT NULL, -- FULL, INCREMENTAL, INTRADAY
    StartTime DATETIME2 NOT NULL DEFAULT GETDATE(),
    EndTime DATETIME2,
    Status NVARCHAR(50) NOT NULL DEFAULT 'RUNNING', -- RUNNING, COMPLETED, FAILED
    ErrorCount INT NOT NULL DEFAULT 0,
    RecordsProcessed BIGINT,
    CreatedBy NVARCHAR(100) NOT NULL DEFAULT SYSTEM_USER,
    INDEX IX_ProcessingSessions_Date_Type (ProcessingDate, SessionType),
    INDEX IX_ProcessingSessions_Status (Status)
);

-- Processing Errors
CREATE TABLE control.ProcessingErrors (
    ErrorID BIGINT IDENTITY(1,1) PRIMARY KEY,
    SessionID BIGINT NOT NULL,
    ErrorDate DATETIME2 NOT NULL DEFAULT GETDATE(),
    PackageName NVARCHAR(100),
    TaskName NVARCHAR(100),
    ErrorCode NVARCHAR(50),
    ErrorDescription NVARCHAR(1000),
    ErrorSeverity NVARCHAR(20) NOT NULL, -- INFO, WARNING, ERROR, CRITICAL
    IsResolved BIT NOT NULL DEFAULT 0,
    ResolvedBy NVARCHAR(100),
    ResolvedDate DATETIME2,
    FOREIGN KEY (SessionID) REFERENCES control.ProcessingSessions(SessionID),
    INDEX IX_ProcessingErrors_Session_Date (SessionID, ErrorDate),
    INDEX IX_ProcessingErrors_Severity (ErrorSeverity)
);

-- =============================================
-- CREATE SCHEMAS
-- =============================================

-- Create schemas if they don't exist
IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'ref')
    EXEC('CREATE SCHEMA ref');

IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'market')
    EXEC('CREATE SCHEMA market');

IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'trading')
    EXEC('CREATE SCHEMA trading');

IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'risk')
    EXEC('CREATE SCHEMA risk');

IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'regulatory')
    EXEC('CREATE SCHEMA regulatory');

IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'stress')
    EXEC('CREATE SCHEMA stress');

IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'monitoring')
    EXEC('CREATE SCHEMA monitoring');

IF NOT EXISTS (SELECT * FROM sys.schemas WHERE name = 'control')
    EXEC('CREATE SCHEMA control');

PRINT 'Financial Risk Management Database schema created successfully.';
GO