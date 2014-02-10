using System;
using System.Data;
using System.Data.SqlClient;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.SqlServer.Dts.Pipeline.Wrapper;
using Microsoft.SqlServer.Dts.Runtime.Wrapper;

namespace FinancialRiskManagement.Components
{
    /// <summary>
    /// Advanced Financial Risk Calculation Engine for SSIS
    /// Handles market risk, credit risk, operational risk, and regulatory compliance
    /// </summary>
    public class RiskCalculationEngine : IDTSComponentMetaData100
    {
        private IDTSComponentMetaData100 componentMetaData;
        private IDTSVirtualInput100 virtualInput;
        private IDTSOutput100 output;

        public RiskCalculationEngine()
        {
            // Initialize component
        }

        /// <summary>
        /// Value at Risk (VaR) Calculator using multiple methodologies
        /// </summary>
        public class VaRCalculator
        {
            private readonly string connectionString;
            private readonly double confidenceLevel = 0.95; // 95% confidence level

            public VaRCalculator(string connString)
            {
                connectionString = connString;
            }

            public VaRResult CalculateVaR(VaRRequest request)
            {
                var result = new VaRResult
                {
                    Request = request,
                    CalculationTimestamp = DateTime.Now,
                    VaRMethods = new Dictionary<string, VaRCalculation>()
                };

                try
                {
                    using (var connection = new SqlConnection(connectionString))
                    {
                        connection.Open();
                        
                        // Get historical price data
                        var priceData = GetHistoricalPrices(connection, request);
                        
                        if (priceData.Count >= request.HistoricalDays)
                        {
                            // Calculate returns
                            var returns = CalculateReturns(priceData);
                            
                            // Historical Simulation VaR
                            result.VaRMethods["HistoricalSimulation"] = CalculateHistoricalVaR(returns, request);
                            
                            // Parametric VaR (Normal Distribution)
                            result.VaRMethods["Parametric"] = CalculateParametricVaR(returns, request);
                            
                            // Monte Carlo VaR
                            result.VaRMethods["MonteCarlo"] = CalculateMonteCarloVaR(returns, request);
                            
                            // Expected Shortfall (Conditional VaR)
                            result.ExpectedShortfall = CalculateExpectedShortfall(returns, request);
                            
                            // Determine recommended VaR
                            result.RecommendedVaR = DetermineRecommendedVaR(result.VaRMethods);
                            
                            // Risk assessment
                            result.RiskAssessment = AssessRiskLevel(result.RecommendedVaR, request.PortfolioValue);
                        }
                        else
                        {
                            result.ErrorMessage = "Insufficient historical data for VaR calculation";
                        }
                    }
                }
                catch (Exception ex)
                {
                    result.ErrorMessage = ex.Message;
                }

                return result;
            }

            private List<PriceData> GetHistoricalPrices(SqlConnection connection, VaRRequest request)
            {
                var prices = new List<PriceData>();
                var query = @"
                    SELECT TOP (@Days) PriceDate, ClosePrice, Volume
                    FROM Financial.Market_Prices 
                    WHERE Symbol = @Symbol 
                      AND PriceDate <= @AsOfDate
                    ORDER BY PriceDate DESC";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@Symbol", request.Symbol);
                    command.Parameters.AddWithValue("@Days", request.HistoricalDays);
                    command.Parameters.AddWithValue("@AsOfDate", request.AsOfDate);

                    using (var reader = command.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            prices.Add(new PriceData
                            {
                                Date = reader.GetDateTime("PriceDate"),
                                Price = reader.GetDouble("ClosePrice"),
                                Volume = reader.GetInt64("Volume")
                            });
                        }
                    }
                }

                return prices.OrderBy(p => p.Date).ToList();
            }

            private List<double> CalculateReturns(List<PriceData> prices)
            {
                var returns = new List<double>();
                
                for (int i = 1; i < prices.Count; i++)
                {
                    var returnValue = Math.Log(prices[i].Price / prices[i - 1].Price);
                    returns.Add(returnValue);
                }

                return returns;
            }

            private VaRCalculation CalculateHistoricalVaR(List<double> returns, VaRRequest request)
            {
                var sortedReturns = returns.OrderBy(r => r).ToList();
                var percentileIndex = (int)Math.Floor((1 - confidenceLevel) * sortedReturns.Count);
                var varReturn = sortedReturns[percentileIndex];
                var varAmount = request.PortfolioValue * Math.Abs(varReturn);

                return new VaRCalculation
                {
                    Method = "Historical Simulation",
                    VaRAmount = varAmount,
                    VaRPercentage = Math.Abs(varReturn) * 100,
                    ConfidenceLevel = confidenceLevel,
                    HoldingPeriod = request.HoldingPeriodDays,
                    Description = $"Historical VaR based on {returns.Count} historical observations"
                };
            }

            private VaRCalculation CalculateParametricVaR(List<double> returns, VaRRequest request)
            {
                var mean = returns.Average();
                var variance = returns.Select(r => Math.Pow(r - mean, 2)).Average();
                var stdDev = Math.Sqrt(variance);
                
                // Z-score for 95% confidence level
                var zScore = 1.645; // For 95% confidence level
                
                var varReturn = mean - (zScore * stdDev);
                var varAmount = request.PortfolioValue * Math.Abs(varReturn) * Math.Sqrt(request.HoldingPeriodDays);

                return new VaRCalculation
                {
                    Method = "Parametric (Normal Distribution)",
                    VaRAmount = varAmount,
                    VaRPercentage = Math.Abs(varReturn) * 100,
                    ConfidenceLevel = confidenceLevel,
                    HoldingPeriod = request.HoldingPeriodDays,
                    Description = $"Parametric VaR assuming normal distribution (μ={mean:F4}, σ={stdDev:F4})"
                };
            }

            private VaRCalculation CalculateMonteCarloVaR(List<double> returns, VaRRequest request)
            {
                var mean = returns.Average();
                var stdDev = Math.Sqrt(returns.Select(r => Math.Pow(r - mean, 2)).Average());
                var random = new Random();
                var simulations = new List<double>();
                var numSimulations = 10000;

                // Monte Carlo simulation
                for (int i = 0; i < numSimulations; i++)
                {
                    var u1 = 1.0 - random.NextDouble();
                    var u2 = 1.0 - random.NextDouble();
                    var randStdNormal = Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Sin(2.0 * Math.PI * u2);
                    var simulatedReturn = mean + stdDev * randStdNormal;
                    simulations.Add(simulatedReturn);
                }

                var sortedSimulations = simulations.OrderBy(s => s).ToList();
                var percentileIndex = (int)Math.Floor((1 - confidenceLevel) * sortedSimulations.Count);
                var varReturn = sortedSimulations[percentileIndex];
                var varAmount = request.PortfolioValue * Math.Abs(varReturn) * Math.Sqrt(request.HoldingPeriodDays);

                return new VaRCalculation
                {
                    Method = "Monte Carlo Simulation",
                    VaRAmount = varAmount,
                    VaRPercentage = Math.Abs(varReturn) * 100,
                    ConfidenceLevel = confidenceLevel,
                    HoldingPeriod = request.HoldingPeriodDays,
                    Description = $"Monte Carlo VaR based on {numSimulations:N0} simulations"
                };
            }

            private double CalculateExpectedShortfall(List<double> returns, VaRRequest request)
            {
                var sortedReturns = returns.OrderBy(r => r).ToList();
                var percentileIndex = (int)Math.Floor((1 - confidenceLevel) * sortedReturns.Count);
                var tailReturns = sortedReturns.Take(percentileIndex + 1);
                var expectedShortfallReturn = tailReturns.Average();
                
                return request.PortfolioValue * Math.Abs(expectedShortfallReturn);
            }

            private VaRCalculation DetermineRecommendedVaR(Dictionary<string, VaRCalculation> methods)
            {
                // Use the median of the three methods as recommended VaR
                var varAmounts = methods.Values.Select(m => m.VaRAmount).OrderBy(v => v).ToList();
                var medianVaR = varAmounts[varAmounts.Count / 2];
                
                var recommendedMethod = methods.Values.First(m => Math.Abs(m.VaRAmount - medianVaR) < 0.01);
                recommendedMethod.Method = "Recommended (Median of Methods)";
                
                return recommendedMethod;
            }

            private RiskLevel AssessRiskLevel(VaRCalculation varCalc, double portfolioValue)
            {
                var varPercentage = (varCalc.VaRAmount / portfolioValue) * 100;
                
                if (varPercentage > 10)
                    return RiskLevel.VeryHigh;
                else if (varPercentage > 5)
                    return RiskLevel.High;
                else if (varPercentage > 2)
                    return RiskLevel.Medium;
                else if (varPercentage > 1)
                    return RiskLevel.Low;
                else
                    return RiskLevel.VeryLow;
            }
        }

        /// <summary>
        /// Credit Risk Assessment Engine
        /// </summary>
        public class CreditRiskEngine
        {
            private readonly string connectionString;

            public CreditRiskEngine(string connString)
            {
                connectionString = connString;
            }

            public CreditRiskResult AssessCreditRisk(CreditRiskRequest request)
            {
                var result = new CreditRiskResult
                {
                    Request = request,
                    AssessmentTimestamp = DateTime.Now,
                    RiskFactors = new List<CreditRiskFactor>()
                };

                try
                {
                    using (var connection = new SqlConnection(connectionString))
                    {
                        connection.Open();
                        
                        // Get counterparty information
                        var counterparty = GetCounterpartyInfo(connection, request.CounterpartyID);
                        
                        if (counterparty != null)
                        {
                            // Assess financial strength
                            AssessFinancialStrength(counterparty, result);
                            
                            // Assess payment history
                            AssessPaymentHistory(connection, request.CounterpartyID, result);
                            
                            // Assess industry risk
                            AssessIndustryRisk(connection, counterparty.Industry, result);
                            
                            // Assess geographic risk
                            AssessGeographicRisk(counterparty.Country, result);
                            
                            // Calculate overall credit score
                            CalculateOverallCreditScore(result);
                            
                            // Determine credit rating
                            DetermineCreditRating(result);
                            
                            // Calculate exposure limits
                            CalculateExposureLimits(result, request.ExposureAmount);
                        }
                        else
                        {
                            result.ErrorMessage = "Counterparty not found";
                        }
                    }
                }
                catch (Exception ex)
                {
                    result.ErrorMessage = ex.Message;
                }

                return result;
            }

            private CounterpartyInfo GetCounterpartyInfo(SqlConnection connection, string counterpartyID)
            {
                var query = @"
                    SELECT CounterpartyName, Industry, Country, CreditRating, 
                           TotalRevenue, TotalAssets, TotalDebt, NetIncome,
                           DebtToEquityRatio, CurrentRatio, InterestCoverageRatio
                    FROM Financial.Counterparties 
                    WHERE CounterpartyID = @CounterpartyID";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@CounterpartyID", counterpartyID);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            return new CounterpartyInfo
                            {
                                CounterpartyID = counterpartyID,
                                CounterpartyName = reader.GetString("CounterpartyName"),
                                Industry = reader.GetString("Industry"),
                                Country = reader.GetString("Country"),
                                CreditRating = reader.IsDBNull("CreditRating") ? null : reader.GetString("CreditRating"),
                                TotalRevenue = reader.IsDBNull("TotalRevenue") ? 0 : reader.GetDouble("TotalRevenue"),
                                TotalAssets = reader.IsDBNull("TotalAssets") ? 0 : reader.GetDouble("TotalAssets"),
                                TotalDebt = reader.IsDBNull("TotalDebt") ? 0 : reader.GetDouble("TotalDebt"),
                                NetIncome = reader.IsDBNull("NetIncome") ? 0 : reader.GetDouble("NetIncome"),
                                DebtToEquityRatio = reader.IsDBNull("DebtToEquityRatio") ? 0 : reader.GetDouble("DebtToEquityRatio"),
                                CurrentRatio = reader.IsDBNull("CurrentRatio") ? 0 : reader.GetDouble("CurrentRatio"),
                                InterestCoverageRatio = reader.IsDBNull("InterestCoverageRatio") ? 0 : reader.GetDouble("InterestCoverageRatio")
                            };
                        }
                    }
                }

                return null;
            }

            private void AssessFinancialStrength(CounterpartyInfo counterparty, CreditRiskResult result)
            {
                // Debt-to-Equity Ratio Assessment
                if (counterparty.DebtToEquityRatio > 2.0)
                {
                    result.RiskFactors.Add(new CreditRiskFactor
                    {
                        FactorType = "Financial Leverage",
                        Description = $"High debt-to-equity ratio: {counterparty.DebtToEquityRatio:F2}",
                        RiskScore = 25,
                        Impact = RiskImpact.High
                    });
                }
                else if (counterparty.DebtToEquityRatio > 1.0)
                {
                    result.RiskFactors.Add(new CreditRiskFactor
                    {
                        FactorType = "Financial Leverage",
                        Description = $"Moderate debt-to-equity ratio: {counterparty.DebtToEquityRatio:F2}",
                        RiskScore = 10,
                        Impact = RiskImpact.Medium
                    });
                }

                // Current Ratio Assessment
                if (counterparty.CurrentRatio < 1.0)
                {
                    result.RiskFactors.Add(new CreditRiskFactor
                    {
                        FactorType = "Liquidity",
                        Description = $"Poor liquidity - Current ratio: {counterparty.CurrentRatio:F2}",
                        RiskScore = 20,
                        Impact = RiskImpact.High
                    });
                }
                else if (counterparty.CurrentRatio < 1.5)
                {
                    result.RiskFactors.Add(new CreditRiskFactor
                    {
                        FactorType = "Liquidity",
                        Description = $"Adequate liquidity - Current ratio: {counterparty.CurrentRatio:F2}",
                        RiskScore = 5,
                        Impact = RiskImpact.Low
                    });
                }

                // Interest Coverage Ratio Assessment
                if (counterparty.InterestCoverageRatio < 2.0)
                {
                    result.RiskFactors.Add(new CreditRiskFactor
                    {
                        FactorType = "Interest Coverage",
                        Description = $"Low interest coverage: {counterparty.InterestCoverageRatio:F2}x",
                        RiskScore = 30,
                        Impact = RiskImpact.High
                    });
                }
                else if (counterparty.InterestCoverageRatio < 5.0)
                {
                    result.RiskFactors.Add(new CreditRiskFactor
                    {
                        FactorType = "Interest Coverage",
                        Description = $"Moderate interest coverage: {counterparty.InterestCoverageRatio:F2}x",
                        RiskScore = 10,
                        Impact = RiskImpact.Medium
                    });
                }

                // Profitability Assessment
                if (counterparty.NetIncome < 0)
                {
                    result.RiskFactors.Add(new CreditRiskFactor
                    {
                        FactorType = "Profitability",
                        Description = "Negative net income",
                        RiskScore = 25,
                        Impact = RiskImpact.High
                    });
                }
            }

            private void AssessPaymentHistory(SqlConnection connection, string counterpartyID, CreditRiskResult result)
            {
                var query = @"
                    SELECT 
                        COUNT(*) as TotalPayments,
                        COUNT(CASE WHEN DaysLate = 0 THEN 1 END) as OnTimePayments,
                        COUNT(CASE WHEN DaysLate > 30 THEN 1 END) as LatePayments,
                        AVG(CAST(DaysLate AS FLOAT)) as AvgDaysLate,
                        MAX(DaysLate) as MaxDaysLate
                    FROM Financial.Payment_History 
                    WHERE CounterpartyID = @CounterpartyID 
                      AND PaymentDate >= DATEADD(YEAR, -2, GETDATE())";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@CounterpartyID", counterpartyID);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read() && reader.GetInt32("TotalPayments") > 0)
                        {
                            var totalPayments = reader.GetInt32("TotalPayments");
                            var onTimePayments = reader.GetInt32("OnTimePayments");
                            var latePayments = reader.GetInt32("LatePayments");
                            var avgDaysLate = reader.GetDouble("AvgDaysLate");
                            var maxDaysLate = reader.GetInt32("MaxDaysLate");

                            var onTimePercentage = (double)onTimePayments / totalPayments * 100;

                            if (onTimePercentage < 80)
                            {
                                result.RiskFactors.Add(new CreditRiskFactor
                                {
                                    FactorType = "Payment History",
                                    Description = $"Poor payment history: {onTimePercentage:F1}% on-time payments",
                                    RiskScore = 35,
                                    Impact = RiskImpact.High
                                });
                            }
                            else if (onTimePercentage < 95)
                            {
                                result.RiskFactors.Add(new CreditRiskFactor
                                {
                                    FactorType = "Payment History",
                                    Description = $"Fair payment history: {onTimePercentage:F1}% on-time payments",
                                    RiskScore = 15,
                                    Impact = RiskImpact.Medium
                                });
                            }

                            if (maxDaysLate > 90)
                            {
                                result.RiskFactors.Add(new CreditRiskFactor
                                {
                                    FactorType = "Payment Delays",
                                    Description = $"Severe payment delays: Maximum {maxDaysLate} days late",
                                    RiskScore = 20,
                                    Impact = RiskImpact.High
                                });
                            }
                        }
                    }
                }
            }

            private void AssessIndustryRisk(SqlConnection connection, string industry, CreditRiskResult result)
            {
                // Industry risk mapping (simplified)
                var industryRiskScores = new Dictionary<string, int>
                {
                    { "Oil & Gas", 25 },
                    { "Airlines", 30 },
                    { "Retail", 20 },
                    { "Real Estate", 15 },
                    { "Technology", 10 },
                    { "Healthcare", 8 },
                    { "Utilities", 5 }
                };

                if (industryRiskScores.ContainsKey(industry))
                {
                    var riskScore = industryRiskScores[industry];
                    result.RiskFactors.Add(new CreditRiskFactor
                    {
                        FactorType = "Industry Risk",
                        Description = $"Industry: {industry}",
                        RiskScore = riskScore,
                        Impact = riskScore > 20 ? RiskImpact.High : riskScore > 10 ? RiskImpact.Medium : RiskImpact.Low
                    });
                }
            }

            private void AssessGeographicRisk(string country, CreditRiskResult result)
            {
                // Country risk mapping (simplified)
                var countryRiskScores = new Dictionary<string, int>
                {
                    { "USA", 2 },
                    { "Germany", 3 },
                    { "Japan", 4 },
                    { "UK", 5 },
                    { "China", 15 },
                    { "Brazil", 20 },
                    { "Russia", 25 },
                    { "Argentina", 30 }
                };

                if (countryRiskScores.ContainsKey(country))
                {
                    var riskScore = countryRiskScores[country];
                    if (riskScore > 10)
                    {
                        result.RiskFactors.Add(new CreditRiskFactor
                        {
                            FactorType = "Country Risk",
                            Description = $"Country: {country}",
                            RiskScore = riskScore,
                            Impact = riskScore > 20 ? RiskImpact.High : RiskImpact.Medium
                        });
                    }
                }
            }

            private void CalculateOverallCreditScore(CreditRiskResult result)
            {
                var totalRiskScore = result.RiskFactors.Sum(rf => rf.RiskScore);
                result.OverallCreditScore = Math.Max(0, 100 - totalRiskScore);
            }

            private void DetermineCreditRating(CreditRiskResult result)
            {
                if (result.OverallCreditScore >= 90)
                    result.CreditRating = "AAA";
                else if (result.OverallCreditScore >= 80)
                    result.CreditRating = "AA";
                else if (result.OverallCreditScore >= 70)
                    result.CreditRating = "A";
                else if (result.OverallCreditScore >= 60)
                    result.CreditRating = "BBB";
                else if (result.OverallCreditScore >= 50)
                    result.CreditRating = "BB";
                else if (result.OverallCreditScore >= 40)
                    result.CreditRating = "B";
                else if (result.OverallCreditScore >= 30)
                    result.CreditRating = "CCC";
                else
                    result.CreditRating = "D";
            }

            private void CalculateExposureLimits(CreditRiskResult result, double requestedExposure)
            {
                // Calculate recommended exposure limit based on credit score
                var baseLimit = result.OverallCreditScore >= 70 ? 10000000 : // $10M for investment grade
                               result.OverallCreditScore >= 50 ? 5000000 :   // $5M for speculative grade
                               result.OverallCreditScore >= 30 ? 1000000 :   // $1M for high risk
                               500000;                                       // $500K for very high risk

                result.RecommendedExposureLimit = baseLimit;
                result.RequestedExposure = requestedExposure;
                result.ExposureRecommendation = requestedExposure <= baseLimit ? 
                    ExposureRecommendation.Approve : 
                    ExposureRecommendation.Reduce;
            }
        }

        /// <summary>
        /// Operational Risk Assessment Engine
        /// </summary>
        public class OperationalRiskEngine
        {
            private readonly string connectionString;

            public OperationalRiskEngine(string connString)
            {
                connectionString = connString;
            }

            public OperationalRiskResult AssessOperationalRisk(OperationalRiskRequest request)
            {
                var result = new OperationalRiskResult
                {
                    Request = request,
                    AssessmentTimestamp = DateTime.Now,
                    RiskCategories = new List<OperationalRiskCategory>(),
                    KeyRiskIndicators = new List<KeyRiskIndicator>()
                };

                try
                {
                    using (var connection = new SqlConnection(connectionString))
                    {
                        connection.Open();
                        
                        // Assess operational risk categories
                        AssessInternalFraud(connection, request, result);
                        AssessExternalFraud(connection, request, result);
                        AssessEmploymentPractices(connection, request, result);
                        AssessClientsProducts(connection, request, result);
                        AssessDamageToAssets(connection, request, result);
                        AssessBusinessDisruption(connection, request, result);
                        AssessExecutionDelivery(connection, request, result);
                        
                        // Calculate Key Risk Indicators
                        CalculateKRIs(connection, request, result);
                        
                        // Calculate overall operational risk score
                        CalculateOverallOperationalRisk(result);
                        
                        // Determine capital allocation
                        DetermineCapitalAllocation(result);
                    }
                }
                catch (Exception ex)
                {
                    result.ErrorMessage = ex.Message;
                }

                return result;
            }

            private void AssessInternalFraud(SqlConnection connection, OperationalRiskRequest request, OperationalRiskResult result)
            {
                var query = @"
                    SELECT COUNT(*) as IncidentCount, ISNULL(SUM(LossAmount), 0) as TotalLoss
                    FROM Operational.Risk_Events 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND RiskCategory = 'Internal Fraud'
                      AND EventDate >= DATEADD(YEAR, -1, @AsOfDate)";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var incidentCount = reader.GetInt32("IncidentCount");
                            var totalLoss = reader.GetDouble("TotalLoss");

                            result.RiskCategories.Add(new OperationalRiskCategory
                            {
                                CategoryName = "Internal Fraud",
                                IncidentCount = incidentCount,
                                TotalLossAmount = totalLoss,
                                RiskScore = CalculateRiskScore(incidentCount, totalLoss, 100000),
                                Description = "Losses due to acts of fraud, misappropriation of property or circumvention of regulations"
                            });
                        }
                    }
                }
            }

            private void AssessExternalFraud(SqlConnection connection, OperationalRiskRequest request, OperationalRiskResult result)
            {
                var query = @"
                    SELECT COUNT(*) as IncidentCount, ISNULL(SUM(LossAmount), 0) as TotalLoss
                    FROM Operational.Risk_Events 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND RiskCategory = 'External Fraud'
                      AND EventDate >= DATEADD(YEAR, -1, @AsOfDate)";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var incidentCount = reader.GetInt32("IncidentCount");
                            var totalLoss = reader.GetDouble("TotalLoss");

                            result.RiskCategories.Add(new OperationalRiskCategory
                            {
                                CategoryName = "External Fraud",
                                IncidentCount = incidentCount,
                                TotalLossAmount = totalLoss,
                                RiskScore = CalculateRiskScore(incidentCount, totalLoss, 500000),
                                Description = "Losses due to acts by third parties intended to defraud, misappropriate property or circumvent the law"
                            });
                        }
                    }
                }
            }

            private void AssessEmploymentPractices(SqlConnection connection, OperationalRiskRequest request, OperationalRiskResult result)
            {
                var query = @"
                    SELECT COUNT(*) as IncidentCount, ISNULL(SUM(LossAmount), 0) as TotalLoss
                    FROM Operational.Risk_Events 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND RiskCategory = 'Employment Practices'
                      AND EventDate >= DATEADD(YEAR, -1, @AsOfDate)";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var incidentCount = reader.GetInt32("IncidentCount");
                            var totalLoss = reader.GetDouble("TotalLoss");

                            result.RiskCategories.Add(new OperationalRiskCategory
                            {
                                CategoryName = "Employment Practices",
                                IncidentCount = incidentCount,
                                TotalLossAmount = totalLoss,
                                RiskScore = CalculateRiskScore(incidentCount, totalLoss, 250000),
                                Description = "Losses arising from acts inconsistent with employment, health or safety laws"
                            });
                        }
                    }
                }
            }

            private void AssessClientsProducts(SqlConnection connection, OperationalRiskRequest request, OperationalRiskResult result)
            {
                var query = @"
                    SELECT COUNT(*) as IncidentCount, ISNULL(SUM(LossAmount), 0) as TotalLoss
                    FROM Operational.Risk_Events 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND RiskCategory = 'Clients Products'
                      AND EventDate >= DATEADD(YEAR, -1, @AsOfDate)";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var incidentCount = reader.GetInt32("IncidentCount");
                            var totalLoss = reader.GetDouble("TotalLoss");

                            result.RiskCategories.Add(new OperationalRiskCategory
                            {
                                CategoryName = "Clients, Products & Business Practices",
                                IncidentCount = incidentCount,
                                TotalLossAmount = totalLoss,
                                RiskScore = CalculateRiskScore(incidentCount, totalLoss, 1000000),
                                Description = "Losses arising from unintentional or negligent failure to meet professional obligations"
                            });
                        }
                    }
                }
            }

            private void AssessDamageToAssets(SqlConnection connection, OperationalRiskRequest request, OperationalRiskResult result)
            {
                var query = @"
                    SELECT COUNT(*) as IncidentCount, ISNULL(SUM(LossAmount), 0) as TotalLoss
                    FROM Operational.Risk_Events 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND RiskCategory = 'Damage to Physical Assets'
                      AND EventDate >= DATEADD(YEAR, -1, @AsOfDate)";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var incidentCount = reader.GetInt32("IncidentCount");
                            var totalLoss = reader.GetDouble("TotalLoss");

                            result.RiskCategories.Add(new OperationalRiskCategory
                            {
                                CategoryName = "Damage to Physical Assets",
                                IncidentCount = incidentCount,
                                TotalLossAmount = totalLoss,
                                RiskScore = CalculateRiskScore(incidentCount, totalLoss, 2000000),
                                Description = "Losses arising from loss or damage to physical assets from natural disaster or other events"
                            });
                        }
                    }
                }
            }

            private void AssessBusinessDisruption(SqlConnection connection, OperationalRiskRequest request, OperationalRiskResult result)
            {
                var query = @"
                    SELECT COUNT(*) as IncidentCount, ISNULL(SUM(LossAmount), 0) as TotalLoss
                    FROM Operational.Risk_Events 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND RiskCategory = 'Business Disruption'
                      AND EventDate >= DATEADD(YEAR, -1, @AsOfDate)";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var incidentCount = reader.GetInt32("IncidentCount");
                            var totalLoss = reader.GetDouble("TotalLoss");

                            result.RiskCategories.Add(new OperationalRiskCategory
                            {
                                CategoryName = "Business Disruption & System Failures",
                                IncidentCount = incidentCount,
                                TotalLossAmount = totalLoss,
                                RiskScore = CalculateRiskScore(incidentCount, totalLoss, 5000000),
                                Description = "Losses arising from disruption of business or system failures"
                            });
                        }
                    }
                }
            }

            private void AssessExecutionDelivery(SqlConnection connection, OperationalRiskRequest request, OperationalRiskResult result)
            {
                var query = @"
                    SELECT COUNT(*) as IncidentCount, ISNULL(SUM(LossAmount), 0) as TotalLoss
                    FROM Operational.Risk_Events 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND RiskCategory = 'Execution Delivery'
                      AND EventDate >= DATEADD(YEAR, -1, @AsOfDate)";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var incidentCount = reader.GetInt32("IncidentCount");
                            var totalLoss = reader.GetDouble("TotalLoss");

                            result.RiskCategories.Add(new OperationalRiskCategory
                            {
                                CategoryName = "Execution, Delivery & Process Management",
                                IncidentCount = incidentCount,
                                TotalLossAmount = totalLoss,
                                RiskScore = CalculateRiskScore(incidentCount, totalLoss, 750000),
                                Description = "Losses from failed transaction processing or process management"
                            });
                        }
                    }
                }
            }

            private void CalculateKRIs(SqlConnection connection, OperationalRiskRequest request, OperationalRiskResult result)
            {
                // Staff Turnover KRI
                var staffTurnoverQuery = @"
                    SELECT CAST(COUNT(CASE WHEN TerminationDate IS NOT NULL THEN 1 END) AS FLOAT) / COUNT(*) * 100 as TurnoverRate
                    FROM HR.Employees 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND (HireDate <= DATEADD(YEAR, -1, @AsOfDate) OR TerminationDate >= DATEADD(YEAR, -1, @AsOfDate))";

                using (var command = new SqlCommand(staffTurnoverQuery, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read() && !reader.IsDBNull("TurnoverRate"))
                        {
                            var turnoverRate = reader.GetDouble("TurnoverRate");
                            result.KeyRiskIndicators.Add(new KeyRiskIndicator
                            {
                                KRIName = "Staff Turnover Rate",
                                CurrentValue = turnoverRate,
                                ThresholdValue = 15.0,
                                Unit = "Percent",
                                Status = turnoverRate > 15.0 ? KRIStatus.Breach : turnoverRate > 12.0 ? KRIStatus.Warning : KRIStatus.Normal
                            });
                        }
                    }
                }

                // System Downtime KRI
                var downtimeQuery = @"
                    SELECT ISNULL(SUM(DowntimeHours), 0) as TotalDowntime
                    FROM IT.System_Downtime 
                    WHERE BusinessUnit = @BusinessUnit 
                      AND DowntimeDate >= DATEADD(MONTH, -1, @AsOfDate)";

                using (var command = new SqlCommand(downtimeQuery, connection))
                {
                    command.Parameters.AddWithValue("@BusinessUnit", request.BusinessUnit);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var totalDowntime = reader.GetDouble("TotalDowntime");
                            result.KeyRiskIndicators.Add(new KeyRiskIndicator
                            {
                                KRIName = "System Downtime",
                                CurrentValue = totalDowntime,
                                ThresholdValue = 4.0,
                                Unit = "Hours",
                                Status = totalDowntime > 4.0 ? KRIStatus.Breach : totalDowntime > 2.0 ? KRIStatus.Warning : KRIStatus.Normal
                            });
                        }
                    }
                }
            }

            private int CalculateRiskScore(int incidentCount, double totalLoss, double baseLoss)
            {
                var frequencyScore = Math.Min(incidentCount * 10, 50); // Max 50 points for frequency
                var severityScore = Math.Min((int)(totalLoss / baseLoss * 25), 50); // Max 50 points for severity
                return frequencyScore + severityScore;
            }

            private void CalculateOverallOperationalRisk(OperationalRiskResult result)
            {
                result.OverallRiskScore = result.RiskCategories.Sum(rc => rc.RiskScore);
                result.TotalLossAmount = result.RiskCategories.Sum(rc => rc.TotalLossAmount);
                
                if (result.OverallRiskScore > 300)
                    result.RiskLevel = RiskLevel.VeryHigh;
                else if (result.OverallRiskScore > 200)
                    result.RiskLevel = RiskLevel.High;
                else if (result.OverallRiskScore > 100)
                    result.RiskLevel = RiskLevel.Medium;
                else if (result.OverallRiskScore > 50)
                    result.RiskLevel = RiskLevel.Low;
                else
                    result.RiskLevel = RiskLevel.VeryLow;
            }

            private void DetermineCapitalAllocation(OperationalRiskResult result)
            {
                // Basic Indicator Approach for operational risk capital
                var grossIncome = 100000000; // This should come from actual data
                result.CapitalRequirement = grossIncome * 0.15; // 15% of gross income
            }
        }

        /// <summary>
        /// Liquidity Risk Assessment Engine
        /// </summary>
        public class LiquidityRiskEngine
        {
            private readonly string connectionString;

            public LiquidityRiskEngine(string connString)
            {
                connectionString = connString;
            }

            public LiquidityRiskResult AssessLiquidityRisk(LiquidityRiskRequest request)
            {
                var result = new LiquidityRiskResult
                {
                    Request = request,
                    AssessmentTimestamp = DateTime.Now,
                    LiquidityMetrics = new List<LiquidityMetric>()
                };

                try
                {
                    using (var connection = new SqlConnection(connectionString))
                    {
                        connection.Open();
                        
                        // Calculate Liquidity Coverage Ratio (LCR)
                        CalculateLCR(connection, request, result);
                        
                        // Calculate Net Stable Funding Ratio (NSFR)
                        CalculateNSFR(connection, request, result);
                        
                        // Assess funding concentration
                        AssessFundingConcentration(connection, request, result);
                        
                        // Perform liquidity stress testing
                        PerformLiquidityStressTesting(connection, request, result);
                        
                        // Calculate overall liquidity risk score
                        CalculateOverallLiquidityRisk(result);
                    }
                }
                catch (Exception ex)
                {
                    result.ErrorMessage = ex.Message;
                }

                return result;
            }

            private void CalculateLCR(SqlConnection connection, LiquidityRiskRequest request, LiquidityRiskResult result)
            {
                var query = @"
                    SELECT 
                        SUM(CASE WHEN AssetType IN ('Cash', 'Central Bank Reserves', 'Government Securities') 
                                 THEN MarketValue * (1 - HaircutPercent/100.0) ELSE 0 END) as HQLA,
                        SUM(CASE WHEN LiabilityType = 'Deposit' AND Maturity <= 30 
                                 THEN OutflowAmount ELSE 0 END) as NetCashOutflows
                    FROM Liquidity.Positions 
                    WHERE PortfolioID = @PortfolioID 
                      AND AsOfDate = @AsOfDate";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@PortfolioID", request.PortfolioID);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var hqla = reader.IsDBNull("HQLA") ? 0 : reader.GetDouble("HQLA");
                            var netCashOutflows = reader.IsDBNull("NetCashOutflows") ? 0 : reader.GetDouble("NetCashOutflows");
                            var lcr = netCashOutflows > 0 ? (hqla / netCashOutflows) * 100 : 999.99;

                            result.LiquidityMetrics.Add(new LiquidityMetric
                            {
                                MetricName = "Liquidity Coverage Ratio (LCR)",
                                Value = lcr,
                                Threshold = 100.0,
                                Unit = "Percent",
                                Status = lcr >= 100 ? LiquidityStatus.Compliant : lcr >= 90 ? LiquidityStatus.Warning : LiquidityStatus.NonCompliant,
                                Description = $"HQLA: ${hqla:N0}, Net Cash Outflows: ${netCashOutflows:N0}"
                            });
                        }
                    }
                }
            }

            private void CalculateNSFR(SqlConnection connection, LiquidityRiskRequest request, LiquidityRiskResult result)
            {
                var query = @"
                    SELECT 
                        SUM(CASE WHEN FundingType IN ('Retail Deposits', 'Corporate Deposits') 
                                 THEN FundingAmount * StabilityFactor/100.0 ELSE 0 END) as ASF,
                        SUM(CASE WHEN AssetType IN ('Loans', 'Securities') 
                                 THEN AssetAmount * RequiredFundingFactor/100.0 ELSE 0 END) as RSF
                    FROM Liquidity.Funding_Positions 
                    WHERE PortfolioID = @PortfolioID 
                      AND AsOfDate = @AsOfDate";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@PortfolioID", request.PortfolioID);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var asf = reader.IsDBNull("ASF") ? 0 : reader.GetDouble("ASF");
                            var rsf = reader.IsDBNull("RSF") ? 0 : reader.GetDouble("RSF");
                            var nsfr = rsf > 0 ? (asf / rsf) * 100 : 999.99;

                            result.LiquidityMetrics.Add(new LiquidityMetric
                            {
                                MetricName = "Net Stable Funding Ratio (NSFR)",
                                Value = nsfr,
                                Threshold = 100.0,
                                Unit = "Percent",
                                Status = nsfr >= 100 ? LiquidityStatus.Compliant : nsfr >= 90 ? LiquidityStatus.Warning : LiquidityStatus.NonCompliant,
                                Description = $"Available Stable Funding: ${asf:N0}, Required Stable Funding: ${rsf:N0}"
                            });
                        }
                    }
                }
            }

            private void AssessFundingConcentration(SqlConnection connection, LiquidityRiskRequest request, LiquidityRiskResult result)
            {
                var query = @"
                    SELECT TOP 1 
                        FundingSource,
                        SUM(FundingAmount) as TotalFunding,
                        SUM(FundingAmount) / (SELECT SUM(FundingAmount) FROM Liquidity.Funding_Sources WHERE PortfolioID = @PortfolioID) * 100 as ConcentrationPercent
                    FROM Liquidity.Funding_Sources 
                    WHERE PortfolioID = @PortfolioID 
                      AND AsOfDate = @AsOfDate
                    GROUP BY FundingSource
                    ORDER BY SUM(FundingAmount) DESC";

                using (var command = new SqlCommand(query, connection))
                {
                    command.Parameters.AddWithValue("@PortfolioID", request.PortfolioID);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var concentrationPercent = reader.GetDouble("ConcentrationPercent");
                            var fundingSource = reader.GetString("FundingSource");

                            result.LiquidityMetrics.Add(new LiquidityMetric
                            {
                                MetricName = "Funding Concentration",
                                Value = concentrationPercent,
                                Threshold = 25.0,
                                Unit = "Percent",
                                Status = concentrationPercent > 25 ? LiquidityStatus.NonCompliant : concentrationPercent > 20 ? LiquidityStatus.Warning : LiquidityStatus.Compliant,
                                Description = $"Largest funding source ({fundingSource}): {concentrationPercent:F1}%"
                            });
                        }
                    }
                }
            }

            private void PerformLiquidityStressTesting(SqlConnection connection, LiquidityRiskRequest request, LiquidityRiskResult result)
            {
                // Mild stress scenario: 10% deposit outflow
                var mildStressQuery = @"
                    SELECT 
                        SUM(CASE WHEN AssetType IN ('Cash', 'Government Securities') THEN MarketValue ELSE 0 END) as LiquidAssets,
                        SUM(CASE WHEN LiabilityType = 'Deposit' THEN OutflowAmount * 0.10 ELSE 0 END) as StressOutflows
                    FROM Liquidity.Positions 
                    WHERE PortfolioID = @PortfolioID AND AsOfDate = @AsOfDate";

                using (var command = new SqlCommand(mildStressQuery, connection))
                {
                    command.Parameters.AddWithValue("@PortfolioID", request.PortfolioID);
                    command.Parameters.AddWithValue("@AsOfDate", request.AssessmentDate);

                    using (var reader = command.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            var liquidAssets = reader.IsDBNull("LiquidAssets") ? 0 : reader.GetDouble("LiquidAssets");
                            var stressOutflows = reader.IsDBNull("StressOutflows") ? 0 : reader.GetDouble("StressOutflows");
                            var survivalDays = stressOutflows > 0 ? liquidAssets / (stressOutflows / 30) : 999;

                            result.LiquidityMetrics.Add(new LiquidityMetric
                            {
                                MetricName = "Mild Stress Survival Period",
                                Value = survivalDays,
                                Threshold = 30.0,
                                Unit = "Days",
                                Status = survivalDays >= 30 ? LiquidityStatus.Compliant : survivalDays >= 14 ? LiquidityStatus.Warning : LiquidityStatus.NonCompliant,
                                Description = $"Survival period under 10% deposit outflow stress"
                            });
                        }
                    }
                }
            }

            private void CalculateOverallLiquidityRisk(LiquidityRiskResult result)
            {
                var nonCompliantCount = result.LiquidityMetrics.Count(m => m.Status == LiquidityStatus.NonCompliant);
                var warningCount = result.LiquidityMetrics.Count(m => m.Status == LiquidityStatus.Warning);

                if (nonCompliantCount > 0)
                    result.OverallRiskLevel = RiskLevel.High;
                else if (warningCount > 1)
                    result.OverallRiskLevel = RiskLevel.Medium;
                else if (warningCount > 0)
                    result.OverallRiskLevel = RiskLevel.Low;
                else
                    result.OverallRiskLevel = RiskLevel.VeryLow;

                result.ComplianceStatus = nonCompliantCount == 0 ? "Compliant" : "Non-Compliant";
            }
        }
    }

    // Supporting data structures
    public class OperationalRiskRequest
    {
        public string BusinessUnit { get; set; }
        public DateTime AssessmentDate { get; set; }
    }

    public class OperationalRiskResult
    {
        public OperationalRiskRequest Request { get; set; }
        public DateTime AssessmentTimestamp { get; set; }
        public List<OperationalRiskCategory> RiskCategories { get; set; }
        public List<KeyRiskIndicator> KeyRiskIndicators { get; set; }
        public int OverallRiskScore { get; set; }
        public double TotalLossAmount { get; set; }
        public RiskLevel RiskLevel { get; set; }
        public double CapitalRequirement { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class OperationalRiskCategory
    {
        public string CategoryName { get; set; }
        public int IncidentCount { get; set; }
        public double TotalLossAmount { get; set; }
        public int RiskScore { get; set; }
        public string Description { get; set; }
    }

    public class KeyRiskIndicator
    {
        public string KRIName { get; set; }
        public double CurrentValue { get; set; }
        public double ThresholdValue { get; set; }
        public string Unit { get; set; }
        public KRIStatus Status { get; set; }
    }

    public class LiquidityRiskRequest
    {
        public string PortfolioID { get; set; }
        public DateTime AssessmentDate { get; set; }
    }

    public class LiquidityRiskResult
    {
        public LiquidityRiskRequest Request { get; set; }
        public DateTime AssessmentTimestamp { get; set; }
        public List<LiquidityMetric> LiquidityMetrics { get; set; }
        public RiskLevel OverallRiskLevel { get; set; }
        public string ComplianceStatus { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class LiquidityMetric
    {
        public string MetricName { get; set; }
        public double Value { get; set; }
        public double Threshold { get; set; }
        public string Unit { get; set; }
        public LiquidityStatus Status { get; set; }
        public string Description { get; set; }
    }

    public enum KRIStatus
    {
        Normal,
        Warning,
        Breach
    }

    public enum LiquidityStatus
    {
        Compliant,
        Warning,
        NonCompliant
    }
    public class VaRRequest
    {
        public string Symbol { get; set; }
        public double PortfolioValue { get; set; }
        public DateTime AsOfDate { get; set; }
        public int HistoricalDays { get; set; } = 252; // 1 year of trading days
        public int HoldingPeriodDays { get; set; } = 1;
    }

    public class VaRResult
    {
        public VaRRequest Request { get; set; }
        public DateTime CalculationTimestamp { get; set; }
        public Dictionary<string, VaRCalculation> VaRMethods { get; set; }
        public VaRCalculation RecommendedVaR { get; set; }
        public double ExpectedShortfall { get; set; }
        public RiskLevel RiskAssessment { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class VaRCalculation
    {
        public string Method { get; set; }
        public double VaRAmount { get; set; }
        public double VaRPercentage { get; set; }
        public double ConfidenceLevel { get; set; }
        public int HoldingPeriod { get; set; }
        public string Description { get; set; }
    }

    public class PriceData
    {
        public DateTime Date { get; set; }
        public double Price { get; set; }
        public long Volume { get; set; }
    }

    public class CreditRiskRequest
    {
        public string CounterpartyID { get; set; }
        public double ExposureAmount { get; set; }
        public DateTime AssessmentDate { get; set; }
    }

    public class CreditRiskResult
    {
        public CreditRiskRequest Request { get; set; }
        public DateTime AssessmentTimestamp { get; set; }
        public List<CreditRiskFactor> RiskFactors { get; set; }
        public double OverallCreditScore { get; set; }
        public string CreditRating { get; set; }
        public double RecommendedExposureLimit { get; set; }
        public double RequestedExposure { get; set; }
        public ExposureRecommendation ExposureRecommendation { get; set; }
        public string ErrorMessage { get; set; }
    }

    public class CreditRiskFactor
    {
        public string FactorType { get; set; }
        public string Description { get; set; }
        public int RiskScore { get; set; }
        public RiskImpact Impact { get; set; }
    }

    public class CounterpartyInfo
    {
        public string CounterpartyID { get; set; }
        public string CounterpartyName { get; set; }
        public string Industry { get; set; }
        public string Country { get; set; }
        public string CreditRating { get; set; }
        public double TotalRevenue { get; set; }
        public double TotalAssets { get; set; }
        public double TotalDebt { get; set; }
        public double NetIncome { get; set; }
        public double DebtToEquityRatio { get; set; }
        public double CurrentRatio { get; set; }
        public double InterestCoverageRatio { get; set; }
    }

    public enum RiskLevel
    {
        VeryLow,
        Low,
        Medium,
        High,
        VeryHigh
    }

    public enum RiskImpact
    {
        Low,
        Medium,
        High,
        Critical
    }

    public enum ExposureRecommendation
    {
        Approve,
        Reduce,
        Reject
    }
}