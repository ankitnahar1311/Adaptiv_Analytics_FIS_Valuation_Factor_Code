using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>Specifies which risk factors should be taken into account in MultiGBMAssetPrice*Models.</summary>
    /// <remarks>Allows Equity Specific Risk to be calculated.</remarks>
    public enum ActiveFactors
    {
        All, Idiosyncratic, General, None
    }

    /// <summary>
    /// Model drift type for curve driven by a stochastic driver.
    /// </summary>
    public enum DriftModel
    {
        Drift_To_Spot,
        Drift_To_Forward
    }

    /// <summary>
    /// Interface for a multi factor model comprising a list of weights, 
    /// an idiosyncratic weight and a property to determine if the 
    /// driving factors are real world drivers or principal components. 
    /// </summary>
    /// <remarks>
    /// The weights are either normalised or not depending on 
    /// the way they are calculated, the model will later normalise 
    /// them according to PCA_Factor value. 
    /// </remarks>
    public interface IMultiFactorModelParameters
    {
        /// <summary>
        /// Colection of weights - one for each factor.
        /// </summary>
        FactorWeightList Weights
        {
            get;
            set;
        }

        /// <summary>
        /// Weight for the idiosyncratic factor.
        /// </summary>
        double Idiosyncratic_Weight
        {
            get;
            set;
        }

        /// <summary>
        /// Indicates whether the factors come from a PCA calibration.
        /// </summary>
        YesNo PCA_Factors
        {
            get;
            set;
        }

        /// <summary>
        /// Weights below this value are set to zero.
        /// </summary>
        double Significance_Threshold
        {
            get;
            set;
        }

        /// <summary>
        /// Return the <see cref="FactorID"/> for this model(parameters) object.
        /// </summary>
        FactorID GetID();

        /// <summary>
        /// Returns the list of factor weights accounting for rounding.
        /// </summary>
        FactorWeightList GetRoundedWeights();

        /// <summary>
        /// Returns the idiosyncratic weight accounting for rounding.
        /// </summary>
        double GetRoundedEpsilon();
    }
    
    /// <summary>
    /// Interface implemented by all multi GOU models.
    /// </summary>
    /// <remarks>
    /// This interface allows calibrations to work with the underlying model directly.
    /// </remarks>
    public interface IMultiGOUModel
    {
        /// <summary>
        /// Return the underlying model.
        /// </summary>
        MultiGOUModel GetUnderlyingModel();
    }

    /// <summary>
    /// Helper methods for multi factor models.
    /// </summary>
    public static class MultiFactorModelHelper
    {
        /// <summary>
        /// Rounds the weights for multi factor to 0 if Abs(weight) is less than CalcUtils.MinProcessWeight and then normalises the resulting weights
        /// for models with with multiple systemic factors (with or without an an idiosyncratic factor).
        /// </summary>
        public static void GetRoundedWeights(out FactorWeightList roundedSystemicWeights, out double roundedIdiosyncraticWeight, FactorWeightList systemicWeights, double idiosyncraticWeight, bool isPCAFactors, double minimumWeight)
        {
            bool isNormalised = true;
            bool isRoundedIdioWeightSignificant = true;
            double sumOfSquareWeightsRoundedToZero = 0.0;

            roundedSystemicWeights = new FactorWeightList();

            for (int i = 0; i < systemicWeights.Count; i++)
            {
                if (Math.Abs(systemicWeights[i].Weight) < minimumWeight)
                {
                    if (systemicWeights[i].Weight != 0.0)
                    {
                        isNormalised = false;
                        sumOfSquareWeightsRoundedToZero += systemicWeights[i].Weight * systemicWeights[i].Weight;
                    }
                }
                else
                {
                    roundedSystemicWeights.Add(new FactorWeight() { Driver = systemicWeights[i].Driver, Weight = systemicWeights[i].Weight });
                }
            }

            if (Math.Abs(idiosyncraticWeight) < minimumWeight)
            {
                isRoundedIdioWeightSignificant = false;
                if (idiosyncraticWeight != 0.0)
                {
                    isNormalised = false;
                    sumOfSquareWeightsRoundedToZero += idiosyncraticWeight * idiosyncraticWeight;
                }
            }

            if (roundedSystemicWeights.Count == 1 && !isRoundedIdioWeightSignificant)
            {
                roundedSystemicWeights[0].Weight = 1.0;
                roundedIdiosyncraticWeight = 0.0;
                isNormalised = true;
            }
            else if (roundedSystemicWeights.Count == 0 && isRoundedIdioWeightSignificant)
            {
                roundedIdiosyncraticWeight = 1.0;
                isNormalised = true;
            }
            else
            {
                roundedIdiosyncraticWeight = isRoundedIdioWeightSignificant ? idiosyncraticWeight : 0.0;
            }

            if (!isNormalised)
            {
                // if PCA, set idiosyncratic weight from sum of squares of systematic weights.
                // Otherwise, multiply each weight by normalising factor.
                if (isPCAFactors)
                {
                    double partialSumSquared = 0.0;
                    double sumSquared = 0.0;

                    foreach (FactorWeight weight in systemicWeights)
                        sumSquared += weight.Weight * weight.Weight;

                    sumSquared += idiosyncraticWeight * idiosyncraticWeight;

                    foreach (FactorWeight weight in roundedSystemicWeights)
                        partialSumSquared += weight.Weight * weight.Weight;

                    roundedIdiosyncraticWeight = Math.Sqrt(Math.Abs(sumSquared - partialSumSquared));
                }
                else
                {
                    double normalisingFactor = 1.0 - sumOfSquareWeightsRoundedToZero > 0.0 ? 1.0 / Math.Sqrt(1.0 - sumOfSquareWeightsRoundedToZero) : 0.0;

                    for (int i = 0; i < roundedSystemicWeights.Count; i++)
                        roundedSystemicWeights[i].Weight *= normalisingFactor;

                    roundedIdiosyncraticWeight *= normalisingFactor;
                }
            }
        }

        /// <summary>
        /// Rounds the weights for multi factors to 0 if Abs(weight) is less than CalcUtils.MinProcessWeight and then normalises the resulting weights
        /// for models with with one systemic factor and one idiosyncratic weight.
        /// </summary>
        public static void GetRoundedWeights(out double roundedSystemicWeight, out double roundedIdiosyncraticWeight, double systemicWeight, double minimumWeight)
        {
            if (Math.Abs(systemicWeight) < minimumWeight)
                roundedSystemicWeight = 0.0;
            else if (Math.Abs(1.0 - systemicWeight * systemicWeight) < minimumWeight * minimumWeight)
                roundedSystemicWeight = 1.0;
            else
                roundedSystemicWeight = systemicWeight;

            roundedIdiosyncraticWeight = Math.Sqrt(1.0 - roundedSystemicWeight * roundedSystemicWeight);
        }

        /// <summary>
        /// Validates weights for models with multiple systemic GBM factors (with or without an idiosyncratic GBM factor).
        /// </summary>
        public static void ValidateMultiFactorWeights(ErrorList errors, FactorWeightList weights, double idiosyncraticWeight, double significanceThreshold, string key)
        {
            if (weights.Count == 0 && idiosyncraticWeight != 1.0)
                errors.Add(ErrorLevel.Info, "No systematic weights are supplied for " + key);

            foreach (FactorWeight weight in weights)
            {
                if (weight.Weight != 0.0 && Math.Abs(weight.Weight) < significanceThreshold)
                    errors.Add(ErrorLevel.Info, string.Format("Systemic factor {0} will be ignored in calculation as its weight is below Significance_Threshold for {1}.", weight.Driver, key));
            }

            if (idiosyncraticWeight != 0.0 && Math.Abs(idiosyncraticWeight) < significanceThreshold)
                errors.Add(ErrorLevel.Info, string.Format("Independent factor will be ignored in calculation as its weight is below Significance_Threshold for {0}.", key));
        }

        /// <summary>
        /// Validates the weights for models with one systemic factor and one idiosyncratic weight.
        /// </summary>
        public static void ValidateMultiFactorWeights(ErrorList errors, double systemicWeight, double significanceThreshold, string key)
        {
            if (systemicWeight != 0.0 && Math.Abs(systemicWeight) < significanceThreshold)
                errors.Add(ErrorLevel.Info, string.Format("Systemic factor will be ignored in calculation as its weight is below Significance_Threshold for {0}.", key));

            double maxProcessWeightNotEqualToOne = Math.Sqrt(1.0 - significanceThreshold * significanceThreshold);
            if (Math.Abs(systemicWeight) < 1.0 && Math.Abs(systemicWeight) > maxProcessWeightNotEqualToOne)
                errors.Add(ErrorLevel.Info, string.Format("Independent factor will be ignored in calculation as its weight is below Significance_Threshold due to systemic factor weight being above {0} for {1}.", maxProcessWeightNotEqualToOne, key));
        }
    }

    /// <summary>
    /// Helper class for implementation of IRiskFactorCoefficients.
    /// </summary>
    public static class MultiGBMCorrelationHelper
    {
        /// <summary>
        /// Calculate risk factor coefficients for a multi-factor GBM model.
        /// </summary>
        public static void CalculateCoefficients(PriceModel priceModel, IStatistics statistics, Type priceFactorType, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            var multiFactorModel = (IMultiFactorModelParameters)priceModel;

            // True if one of the drivers is a beta0 (y-intercept) of a non-normalised multi-factor GBM model
            bool containsMultiFactorModelBeta0Weight = multiFactorModel.Weights.Any(factorWeight => factorWeight.Driver == null);

            // Calculate coefficients only for the response for a non-normalised Multi-factor GBM Asset Price  model
            if (containsMultiFactorModelBeta0Weight)
            {
                CoefficientsWithNullDriver(priceModel, statistics, priceFactorType, modelCorrelatedNormalIndexes, coefficientMatrix);
                return;
            }

            int numberWeights = multiFactorModel.Idiosyncratic_Weight != 0.0 ? multiFactorModel.Weights.Count + 1 : multiFactorModel.Weights.Count;
            if (modelCorrelatedNormalIndexes.Count != numberWeights)
                throw new CalibrationException(string.Format("Incorrect number of correlated normals for {0}.", priceModel.GetKey()));

            if (multiFactorModel.PCA_Factors == YesNo.Yes)
                PCACoefficients(priceModel, statistics, priceFactorType, modelCorrelatedNormalIndexes, coefficientMatrix);
            else
                NonPCACoefficients(multiFactorModel, statistics, priceFactorType, modelCorrelatedNormalIndexes, coefficientMatrix);
        }

        /// <summary>
        /// Calculate correlated normal coefficients for a multi-factor GBM model calibrated with PCA.
        /// </summary>
        private static void PCACoefficients(PriceModel priceModel, IStatistics statistics, Type priceFactorType, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            var multiFactorModel = (IMultiFactorModelParameters)priceModel;

            // Get indexes of correlated normals values in statistics set
            List<int> indexes;
            List<string> points;
            statistics.FindEntries(priceFactorType.Name, priceModel.fID, out indexes, out points);
            if (indexes.Count == 0)
                return; // No statistics for price factor

            double volSquared = CalcUtils.Sqr(StatisticsHelper.GetStatistic(statistics, indexes[0], BasePlugInStatisticsCalculations.VolatilityString, ReturnMethod.Log));

            int primaryRow = -1;
            for (int w = 0; w < multiFactorModel.GetRoundedWeights().Count; ++w)
            {
                if (primaryRow < 0)
                    primaryRow = modelCorrelatedNormalIndexes[w];

                // Get weight for this driver and this asset
                double weight = multiFactorModel.GetRoundedWeights()[w].Weight;

                // Get or create the row for this driver
                CoefficientRow row;
                if (!coefficientMatrix.TryGetValue(modelCorrelatedNormalIndexes[w], out row))
                {
                    row = new CoefficientRow(primaryRow);
                    coefficientMatrix[modelCorrelatedNormalIndexes[w]] = row;
                }

                foreach (int i in indexes)
                {
                    // Set the coefficent for this driver.
                    // The generic normalisation will later divide this coefficient by the driver's eigenvalue.
                    row[i] = volSquared * weight;
                }
            }
        }

        /// <summary>
        /// Calculate correlated normal coefficients for a multi-factor GBM model not calibrated with PCA (regression calibration).
        /// </summary>
        /// <remarks>
        /// Assumes there are factors in the statistics set with the same ID as the risk factors and 
        /// uses the statistics of those factors.
        /// </remarks>
        private static void NonPCACoefficients(IMultiFactorModelParameters multiFactorModel, IStatistics statistics, Type priceFactorType, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            for (int w = 0; w < multiFactorModel.GetRoundedWeights().Count; ++w)
            {
                if (coefficientMatrix.ContainsKey(modelCorrelatedNormalIndexes[w]))
                    continue; // Already have coefficient for this driver

                // Get indexes of factors in statistics set for this driver
                List<int> indexes;
                List<string> points;
                FactorID factorID = new FactorID(multiFactorModel.GetRoundedWeights()[w].Driver);
                if (!statistics.FindEntries(priceFactorType.Name, factorID, out indexes, out points))
                    continue; // No statistics for this driver

                CoefficientRow row = new CoefficientRow(modelCorrelatedNormalIndexes[w]);
                coefficientMatrix[modelCorrelatedNormalIndexes[w]] = row;
                foreach (int i in indexes)
                {
                    row[i] = 1;
                }
            }
        }

        /// <summary>
        /// Calculate risk factor coefficients for a Non-normalised Multi-factor GBM Model.
        /// </summary>
        private static void CoefficientsWithNullDriver(PriceModel priceModel, IStatistics statistics, Type priceFactorType, List<int> riskFactorIndexes, CoefficientMatrix coefficientMatrix)
        {
            // Check that there is only one risk factor, i.e., for the response
            if (riskFactorIndexes.Count != 1)
            {
                throw new CalibrationException(
                    "Expecting a single risk factor for a Non-normalised Multi-factor GBM Model.");
            }

            // Get indexes of factors in statistics set for this driver
            List<int> indexes;
            List<string> points;
            FactorID factorID = new FactorID(priceModel.fID);
            if (!statistics.FindEntries(priceFactorType.Name, factorID, out indexes, out points))
                return; // No statistics for this driver

            CoefficientRow row = new CoefficientRow(riskFactorIndexes[0]);
            coefficientMatrix[riskFactorIndexes[0]] = row;
            foreach (int i in indexes)
            {
                row[i] = 1;
            }
        }
    }

    /// <summary>
    /// Class GBMAssetPriceModel.
    /// </summary>
    [Serializable,
    DisplayName("GBM Asset Price Model")]
    public class GBMAssetPriceModel : AssetPriceModel
    {
        [NonSerialized]
        public LognormalDiffusionProcess fProcess = null;

        protected double fVol = 0.0;
        protected double fDrift = 0.0;

        public double Vol
        {
            get { return fVol; }   set { SetVol(value);   }
        }

        public double Drift
        {
            get { return fDrift; } set { SetDrift(value); }
        }

        /// <summary>
        /// The ID of Risk Factor whose Correlated Normals will be used for diffusing
        /// </summary>
        public string Correlated_Normals
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GBMAssetPriceModel)to;

            // Properties
            obj.Vol = this.Vol;
            obj.Drift = this.Drift;
            obj.Correlated_Normals = Correlated_Normals;

            // Fields
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            FactorID correlatedNormalsId = String.IsNullOrWhiteSpace(Correlated_Normals) ? fID : new FactorID(Correlated_Normals);
            fProcess = riskFactors.Register<LognormalDiffusionProcess>(fID, correlatedNormalsId);
            fProcess.Drift = fDrift;
            fProcess.Vol = fVol;
        }

        /// <summary>
        /// Return the value of the path at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (t <= 0.0)
            {
                vout.Assign(fPriceFactor.GetQuotedSpotPrice());
            }
            else
            {
                fProcess.Path().GetValue(vout, t);
                vout.MultiplyBy(fPriceFactor.GetQuotedSpotPrice());
            }
        }

        /// <summary>
        /// Property accessor for drift.
        /// </summary>
        /// <remarks>
        /// Set the process drift.
        /// </remarks>
        protected void SetDrift(double value)
        {
            if (fProcess != null) { fProcess.Drift = value; }
            fDrift = value;
        }

        /// <summary>
        /// Property accessor for volatility.
        /// </summary>
        /// <remarks>
        /// Set the process volatility.
        /// </remarks>
        protected void SetVol(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0, string.Format("Attempt to set negative volatility for {0} {1}.", fID, Property.DisplayName(GetType())));

            fVol = Math.Max(value, 0.0);
            if (fProcess != null) { fProcess.Vol = fVol; }
        }
    }

    /// <summary>
    /// RiskFactor : WienerProcess for Asset Price.
    /// </summary>
    [Serializable]
    public class AssetWienerProcess : WienerProcess
    {
    }

    /// <summary>
    /// Class MultiGBMAssetPriceModel. 
    /// </summary>
    [Serializable,
    DisplayName("Multi-Factor GBM Asset Price Model")]
    public class MultiGBMAssetPriceModel : AssetPriceModel, IMultiFactorModelParameters, ICorrelatedNormalCoefficients
    {
        [NonSerialized]
        protected List<RiskFactor> fProcesses = null;
        [NonSerialized]
        protected RiskFactor fIndependent = null;
        [NonSerialized]
        protected double fNormalisationCoefficient = 1.0;
        protected double fVol = 0.0;
        protected double fRoundedEpsilon = 0.0;
        protected FactorWeightList fWeights = new FactorWeightList();
        protected FactorWeightList  fRoundedWeights = null;

        /// <summary>
        /// Default constructor.
        /// </summary>
        public MultiGBMAssetPriceModel()
        {
            PCA_Factors = YesNo.No;
            Significance_Threshold = CalcUtils.DefaultMinProcessWeight;
        }

        public double Vol
        {
            get { return fVol; }     set { SetVol(value);     }
        }

        public double Drift
        {
            get;
            set;
        }

        /// <inheritdoc />
        public FactorWeightList Weights
        {
            get
            {
                return fWeights;
            }
            set
            {
                SetWeights(value);
            }
        }

        /// <inheritdoc />
        public double Idiosyncratic_Weight
        {
            get;
            set;
        }

        /// <inheritdoc />
        public YesNo PCA_Factors
        {
            get;
            set;
        }

        public ActiveFactors Active_Factors
        {
            get;
            set;
        }

        /// <inheritdoc />
        public double Significance_Threshold
        {
            get;
            set;
        }

        /// <inheritdoc />
        public FactorWeightList GetRoundedWeights()
        {
            return fRoundedWeights;
        }

        /// <inheritdoc />
        public double GetRoundedEpsilon()
        {
            return fRoundedEpsilon;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (MultiGBMAssetPriceModel)to;

            // Properties
            obj.Vol = this.Vol;
            obj.Drift = this.Drift;
            obj.Weights = this.Weights;
            obj.Idiosyncratic_Weight = this.Idiosyncratic_Weight;
            obj.PCA_Factors = this.PCA_Factors;
            obj.Active_Factors = this.Active_Factors;
            obj.Significance_Threshold = this.Significance_Threshold;

            // Fields
            obj.fRoundedEpsilon = this.fRoundedEpsilon;
            obj.fRoundedWeights = this.fRoundedWeights;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            // True if one of the drivers is a beta0 (y-intercept) of a non-normalised multi-factor GBM model
            bool containsMultiFactorModelBeta0Weight = Weights.Any(factorWeight => factorWeight.Driver == null);

            // Attach a single risk factor process for the response factor for a non-normalised Multi-factor GBM Asset Price  model
            if (containsMultiFactorModelBeta0Weight)
            {
                // Create a process for the response
                fProcesses = new List<RiskFactor> { riskFactors.Register<AssetWienerProcess>(fID) };
                fRoundedWeights = new FactorWeightList();
                fRoundedWeights.Add(new FactorWeight() { Driver = fID.ToCode(), Weight = 1.0 });
                fRoundedEpsilon = 0.0;
                return;
            }

            MultiFactorModelHelper.GetRoundedWeights(out fRoundedWeights, out fRoundedEpsilon, fWeights, Idiosyncratic_Weight, PCA_Factors == YesNo.Yes, Significance_Threshold);

            // Create a process for each driver
            fProcesses = new List<RiskFactor>(fRoundedWeights.Count);

            double sumSquaredWeights = 0.0;

            foreach (var weight in fRoundedWeights)
            {
                AssetWienerProcess process = riskFactors.Register<AssetWienerProcess>(weight.Driver);
                fProcesses.Add(process);
                sumSquaredWeights += weight.Weight * weight.Weight;
            }

            // Calculate the normalisation coefficient if the weights are not normalised
            if (PCA_Factors == YesNo.Yes)
            {
                // PCA calibration needs normalisation
                sumSquaredWeights += fRoundedEpsilon * fRoundedEpsilon;
                fNormalisationCoefficient = Math.Sqrt(sumSquaredWeights);
            }
            else if (fRoundedWeights.Count == 0 && fRoundedEpsilon == 0.0) // no risk factors
            {
                fNormalisationCoefficient = 0.0;
            }
            else
            {
                // Regression calibration produces normalised weights
                fNormalisationCoefficient = 1.0;
            }

            // Set the idiosyncratic factor based on the unaltered name of the factorID.
            if (fRoundedEpsilon != 0.0)
                fIndependent = riskFactors.RegisterIdiosyncratic<AssetWienerProcess>(new FactorID(new string[] { fID.ToCode(), "IDIO" }));
        }

        /// <summary>
        /// Return the values of the path at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (t <= 0.0)
                vout.Assign(fPriceFactor.GetQuotedSpotPrice());
            else if (fNormalisationCoefficient == 0.0) // no risk factors.
                vout.Assign(fPriceFactor.GetQuotedSpotPrice() * Math.Exp(Drift * t));
            else
            {
                if (fIndependent != null && (Active_Factors == ActiveFactors.All || Active_Factors == ActiveFactors.Idiosyncratic))
                {
                    fIndependent.Path().GetValue(vout, t);
                    vout.MultiplyBy(fRoundedEpsilon);
                }
                else
                    vout.Clear();
                if (fProcesses != null && (Active_Factors == ActiveFactors.All || Active_Factors == ActiveFactors.General))
                {
                    using (var cache = Vector.CacheLike(vout))
                    {
                        Vector processValue = cache.Get();
                        VectorEngine.For(0, fProcesses.Count, i =>
                        {
                            fProcesses[i].Path().GetValue(processValue, t);
                            vout.AddProduct(fRoundedWeights[i].Weight, processValue);

                            return LoopAction.Continue;
                        });
                    }
                }

                double volSquared;
                if (fVol > 0.0)
                {
                    volSquared = fVol * fVol;
                    vout.MultiplyBy(fVol / fNormalisationCoefficient);
                }
                else // vol = square of normalisation coefficient
                    volSquared = fNormalisationCoefficient * fNormalisationCoefficient;

                // PriceFactor.Spot * Math.Exp((fDrift - 0.5 * volSquared) * t + vout)
                vout.Add((Drift - 0.5 * volSquared) * t);
                vout.AssignExp(vout);
                vout.MultiplyBy(fPriceFactor.GetQuotedSpotPrice());
            }
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            MultiFactorModelHelper.ValidateMultiFactorWeights(errors, fWeights, Idiosyncratic_Weight, Significance_Threshold, GetKey());
        }

        /// <summary>
        /// ICorrelatedNormalCoefficients implementation.
        /// For each correlated normal in modelCorrelatedNormals, adds a row to coefficientMatrix giving the
        /// coeeficients of that correlated normal with respect the factors in the statistics set.
        /// </summary>
        public virtual void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            MultiGBMCorrelationHelper.CalculateCoefficients(this, statistics, priceFactorType, modelCorrelatedNormalIndexes, coefficientMatrix);
        }

        /// <summary>
        /// Property accessor for volatility.
        /// </summary>
        protected void SetVol(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0, string.Format("Attempt to set negative volatility for {0} {1}.", fID, Property.DisplayName(GetType())));

            fVol = Math.Max(value, 0.0);
        }

        /// <summary>
        /// Accessor for weight list.
        /// </summary>
        protected void SetWeights(FactorWeightList value)
        {
            fWeights.Assign(value);
        }
    }

    /// <summary>
    /// Class GBMPriceIndexModel.
    /// </summary>
    [Serializable,
    DisplayName("GBM Price Index Model")]
    public class GBMPriceIndexModel : PriceIndexModel
    {
        [NonSerialized]
        public LognormalDiffusionProcess fProcess = null;

        protected SeasonalFactor fSeasonalFactor = null;
        protected double fVol = 0.0;
        protected double fDrift = 0.0;
        protected string fSeasonalAdjustment = string.Empty;

        public double Vol
        {
            get { return fVol;     } set {SetVol(value);    }
        }

        public double Drift
        {
            get { return fDrift;   } set {SetDrift(value);  }
        }

        public string Seasonal_Adjustment
        {
            get { return fSeasonalAdjustment; } set { fSeasonalAdjustment = value; }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GBMPriceIndexModel)to;

            // Properties
            obj.Vol = this.Vol;
            obj.Drift = this.Drift;
            obj.Seasonal_Adjustment = this.Seasonal_Adjustment;

            // Fields
            obj.fSeasonalFactor = this.fSeasonalFactor;
        }

        /// <summary>
        /// Register dependent price factors.
        /// </summary>
        public override void RegisterDependent(PriceFactorList factors)
        {
            if (!string.IsNullOrEmpty(Seasonal_Adjustment))
                factors.Register<SeasonalFactor>(Seasonal_Adjustment);
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess       = riskFactors.Register<LognormalDiffusionProcess>(fID);
            fProcess.Drift = fDrift ;
            fProcess.Vol   = fVol ;
        }

        /// <summary>
        /// Fetch the seasonal factor.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            fSeasonalFactor = !string.IsNullOrEmpty(Seasonal_Adjustment) ? factors.Get<SeasonalFactor>(Seasonal_Adjustment) : null;
        }

        /// <summary>
        /// Return the vector of levels at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t, TDate latestPeriodStartAtBaseDate, TDate periodStart)
        {
            double dT = CalcUtils.DaysToYears(periodStart - latestPeriodStartAtBaseDate);
            vout.Assign(fPriceFactor.GetIndex()[latestPeriodStartAtBaseDate]);
            if (dT > 0.0)
            {
                VectorCurve path = fProcess.Path();
                dT = Math.Min(dT, path.LastX());
                if (fSeasonalFactor != null)
                    vout.MultiplyBy(path[dT] * fSeasonalFactor.Get(t, latestPeriodStartAtBaseDate, periodStart));
                else
                    vout.MultiplyBy(path[dT]);
            }
        }

        /// <summary>
        /// Property accessor for drift.
        /// </summary>
        /// <remarks>
        /// Set the process drift.
        /// </remarks>
        protected void SetDrift(double value)
        {
            fDrift = value ;
            if (fProcess != null)
                fProcess.Drift = value;
        }

        /// <summary>
        /// Property accessor for volatility.
        /// </summary>
        /// <remarks>
        /// Set the process volatility.
        /// </remarks>
        protected void SetVol(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0.0, string.Format("Attempt to set negative volatility for {0} {1}.", fID, Property.DisplayName(GetType())));

            fVol = Math.Max(value, 0.0);
            if (fProcess != null)
                fProcess.Vol = fVol;
        }
    }

    /// <summary>
    /// Class GBMPriceIndexDriftModel.
    /// </summary>
    [Serializable,
    DisplayName("GBM Price Index Drift Model")]
    public class GBMPriceIndexDriftModel : PriceIndexDriftModel
    {
        [NonSerialized]
        public LognormalDiffusionProcess fProcess = null;

        protected double fVol = 0.0;
        protected double fLambda = 0.0;

        public double Vol
        {
            get { return fVol; }    set { SetVol(value); }
        }

        public double Lambda
        {
            get { return fLambda; } set { SetLambda(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GBMPriceIndexDriftModel)to;
            obj.Vol = Vol;
            obj.Lambda = Lambda;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess         = riskFactors.Register<LognormalDiffusionProcess>(fID);
            fProcess.Drift   = fLambda ;
            fProcess.Vol     = fVol ;
        }

        /// <summary>
        /// Return the vector of price index levels at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t, TDate latestPeriodStartAtBaseDate, TDate periodStart)
        {
            base.GetValue(vout, t, latestPeriodStartAtBaseDate, periodStart);

            if (periodStart <= latestPeriodStartAtBaseDate)
                return;

            VectorCurve path = fProcess.Path();
            double dT = Math.Min(CalcUtils.DaysToYears(periodStart - latestPeriodStartAtBaseDate), path.LastX());
            vout.MultiplyBy(path[dT]);
        }

        /// <summary>
        /// Property accessor for lambda.
        /// </summary>
        /// <remarks>
        /// Set the process drift.
        /// </remarks>
        protected void SetLambda(double value)
        {
            fLambda = value ;
            if (fProcess != null) { fProcess.Drift = value; }
        }

        /// <summary>
        /// Property accessor for volatility.
        /// </summary>
        /// <remarks>
        /// Set the process volatility.
        /// </remarks>
        protected void SetVol(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0.0, string.Format("Attempt to set negative volatility for {0} {1}.", fID, Property.DisplayName(GetType())));

            fVol = Math.Max(value, 0.0);
            if (fProcess != null) { fProcess.Vol = fVol; }
        }
    }

    /// <summary>
    /// RiskFactor : HazardWienerProcess.
    /// </summary>
    [Serializable,
    DisplayName("Hazard Rate Wiener Process")]
    public class HazardWienerProcess : WienerProcess
    {
    }

    /// <summary>
    /// RiskFactor : InterestWienerProcess.
    /// </summary>
    [Serializable,
    DisplayName("Interest Rate Wiener Process")]
    public class InterestWienerProcess : WienerProcess
    {
    }

    /// <summary>
    /// Implmentation of the MultiGOU model.
    /// </summary>
    /// <remarks>
    /// This can be used as the underlying model for interest rates or survival probabilities.
    /// </remarks>
    [Serializable]
    public sealed class MultiGOUModel
    {
        [NonSerialized]
        private List<InterestWienerProcess> fProcesses;
        [NonSerialized]
        private InterestWienerProcess fIndependent;
        [NonSerialized]
        private double fNormalisationCoefficient = 1.0;
        private VectorCurve fMeanRevertingProcess;
        private double fAlpha;
        private double fRoundedEpsilon;
        private FactorWeightList fWeights = new FactorWeightList();
        private FactorWeightList fRoundedWeights = null;
        private RateCurve fVol = new RateCurve();

        /// <summary>
        /// Default constructor.
        /// </summary>
        public MultiGOUModel()
        {
            Drift_Model = DriftModel.Drift_To_Spot;
            PCA_Factors = YesNo.No;
            Significance_Threshold = CalcUtils.DefaultMinProcessWeight;
        }

        /// <summary>
        /// The mean reversion speed.
        /// </summary>
        public double Mean_Reversion_Speed
        {
            get
            {
                return fAlpha;
            }
            set
            {
                if (Math.Abs(value) >= CalcUtils.MinReversionRate)
                {
                    fAlpha = value;
                }
                else
                {
                    fAlpha = 0.0;
                }
            }
        }

        /// <summary>
        /// The volatility curve.
        /// </summary>
        public RateCurve Vol
        {
            get
            {
                return fVol;
            }
            set
            {
                if (value == null)
                    throw new ArgumentNullException("value", "The vol cannot be null.");

                fVol.Assign(value);
            }
        }

        /// <summary>
        /// A list of factor weights.
        /// </summary>
        public FactorWeightList Weights
        {
            get
            {
                return fWeights;
            }
            set
            {
                if (value == null)
                    throw new ArgumentNullException("value", "The factor weight list cannot be null.");

                fWeights.Assign(value);
            }
        }

        /// <summary>
        /// The significance threshold.
        /// </summary>
        public double Significance_Threshold
        {
            get;
            set;
        }

        /// <summary>
        /// The weight of the idiosynchratic factor.
        /// </summary>
        public double Idiosyncratic_Weight
        {
            get;
            set;
        }

        /// <summary>
        /// The type of drift model.
        /// </summary>
        public DriftModel Drift_Model
        {
            get;
            set;
        }

        /// <summary>
        /// Indicates whether we wish to use PCA factors.
        /// </summary>
        public YesNo PCA_Factors
        {
            get;
            set;
        }

        /// <summary>
        /// The price factor to which this model applies.
        /// </summary>
        public ICurveBase PriceFactor
        {
            get;
            set;
        }

        /// <inheritdoc />
        public void CopyTo(MultiGOUModel obj)
        {
            // Properties
            obj.Mean_Reversion_Speed = this.Mean_Reversion_Speed;
            obj.Vol = this.Vol;
            obj.Weights = this.Weights;
            obj.Significance_Threshold = this.Significance_Threshold;
            obj.Idiosyncratic_Weight = this.Idiosyncratic_Weight;
            obj.Drift_Model = this.Drift_Model;
            obj.PCA_Factors = this.PCA_Factors;

            // Fields
            obj.fMeanRevertingProcess = this.fMeanRevertingProcess;
            obj.fRoundedEpsilon = this.fRoundedEpsilon;
            obj.fRoundedWeights = this.fRoundedWeights;
        }

        /// <summary>
        /// Returns the list of factor weights accounting for rounding.
        /// </summary>
        public FactorWeightList GetRoundedWeights()
        {
            return fRoundedWeights;
        }

        /// <summary>
        /// Returns the idiosyncratic weight accounting for rounding.
        /// </summary>
        public double GetRoundedEpsilon()
        {
            return fRoundedEpsilon;
        }

        /// <summary>
        /// Returns the value at time t of the stochastic factor driving the deterministic curve.
        /// </summary>
        /// <typeparam name="T">Method applies to Wiener Process for Interest Rate and Hazard Rate.</typeparam>
        public static void GBMStochasticFactor<T>(Vector factor, double t, FactorWeightList weights, List<T> processes, T independentProcess, double epsilon, double normalisationCoeff, double vol, double d_V2)
            where T : WienerProcess
        {
            if (independentProcess == null)
            {
                factor.Clear();
            }
            else
            {
                independentProcess.Path().GetValue(factor, t);
                factor.MultiplyBy(epsilon);
            }

            if (processes != null)
            {
                for (int i = 0; i < processes.Count; ++i)
                    factor.AddProduct(weights[i].Weight, processes[i].Path()[t]);
            }

            // fNormalisationCoefficient is zero when the vol is also zero
            double normalisedVol = vol / normalisationCoeff;
            factor.Assign(VectorMath.Exp(factor * normalisedVol - d_V2 * t));
        }

        /// <summary>
        /// Calculate the normalisation coefficient for weights produced by a PCA. 
        /// </summary>
        /// <remarks>Regression calculation returns nornmalised weights already.</remarks>
        public static double InitialiseWeights(YesNo pcaFactors, double systematicWeightsSum, double epsilon)
        {
            double coeff = 1.0;

            //calculate the normalisation coefficient if PCA
            if (pcaFactors == YesNo.Yes)
            {
                systematicWeightsSum += epsilon * epsilon;
                coeff = Math.Sqrt(systematicWeightsSum);
            }
            else if (systematicWeightsSum == 0.0 && epsilon == 0.0)
            {
                coeff = 0.0;
            }

            return coeff;
        }

        /// <summary>
        /// Calculate the mean rate from t to u depending of the drift model type.
        /// </summary>
        public static double MeanRate(double t, double u, ICurveBase priceFactor, DriftModel driftMethod)
        {
            VectorInter meanRate;

            if (driftMethod == DriftModel.Drift_To_Forward)
            {
                // mean rate is the forward rate
                meanRate = priceFactor.GetLogFactor(u) - priceFactor.GetLogFactor(t);
            }
            else
            {
                // mean rate is the inital rate of same tenor
                meanRate = priceFactor.GetLogFactor(u - t);
            }

            double rv = meanRate.V[0];
            meanRate.Release();
            return rv;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public void AttachProcesses(RiskFactorList riskFactors, FactorID factorID)
        {
            MultiFactorModelHelper.GetRoundedWeights(out fRoundedWeights, out fRoundedEpsilon, fWeights, Idiosyncratic_Weight, PCA_Factors == YesNo.Yes, Significance_Threshold);

            // Set systematic factors
            fProcesses = new List<InterestWienerProcess>(fRoundedWeights.Count);
            double sumSquaredWeights = 0.0;
            foreach (var weight in fRoundedWeights)
            {
                InterestWienerProcess process = riskFactors.Register<InterestWienerProcess>(weight.Driver);
                fProcesses.Add(process);
                sumSquaredWeights += weight.Weight * weight.Weight;
            }

            // Set idiosyncratic factor
            if (fRoundedEpsilon != 0.0)
                fIndependent = riskFactors.RegisterIdiosyncratic<InterestWienerProcess>(new FactorID(new string[] { factorID.ToString(), "IDIO" }));

            fNormalisationCoefficient = InitialiseWeights(PCA_Factors, sumSquaredWeights, fRoundedEpsilon);
        }

        /// <summary>
        /// Cache mean reverting process path.
        /// </summary>
        public void Prepare()
        {
            fMeanRevertingProcess = null;

            // Prepare multi factor GOU process only (mean reversion speed = 0 is a multi GBM)
            if (fAlpha > 0.0 && fProcesses != null && fProcesses.Count > 0)
            {
                // Test number of scenarios
                int numberOfScenario = fProcesses[0].Path().VectorSize;
                if (numberOfScenario < 1)
                    return;

                // Test risk factor time points
                DoubleArray processTimes = fProcesses[0].Path().X;
                if (processTimes.Count < 1)
                    return;

                fMeanRevertingProcess = new VectorCurve(numberOfScenario, VectorType.Double, sizeHint: processTimes.Count);
                fMeanRevertingProcess.AppendZeroVector(0.0);

                using (var cache = Vector.Cache(numberOfScenario))
                {
                    double previousTime = 0.0;
                    Vector currentOUProcess = cache.Get();
                    Vector previousOUProcess = cache.GetClear();
                    Vector previousIndependent = cache.GetClear();
                    Vector currentValue = cache.Get();

                    Vector[] previousProcesses = new Vector[fProcesses.Count];
                    for (int k = 0; k < fProcesses.Count; ++k)
                    {
                        previousProcesses[k] = cache.GetClear();
                    }

                    for (int i = 1; i < processTimes.Count; ++i)
                    {
                        double currentTime = processTimes[i];

                        currentOUProcess.Clear();

                        // Calculate systematic components first...
                        for (int k = 0; k < fProcesses.Count; ++k)
                        {
                            currentValue.Assign(fProcesses[k].Path().Y[i]);
                            // Reverse engineer the normal draw from wiener path
                            currentOUProcess.AddProduct(fRoundedWeights[k].Weight, currentValue - previousProcesses[k]);
                            previousProcesses[k].Assign(currentValue);
                        }

                        // Then idiosyncratic component...
                        if (fIndependent != null)
                        {
                            currentValue.Assign(fIndependent.Path().Y[i]);
                            currentOUProcess.AddProduct(fRoundedEpsilon, currentValue - previousIndependent);
                            previousIndependent.Assign(currentValue);
                        }

                        // Finally scale to have the correct variance
                        double expFactor = Math.Exp(fAlpha * (previousTime - currentTime)); // exp(-meanReversionSpeed * dt)

                        currentOUProcess.MultiplyBy(Math.Sqrt((1.0 - expFactor * expFactor) / (2.0 * fAlpha * (currentTime - previousTime))));
                        currentOUProcess.AddProduct(expFactor, previousOUProcess);
                        fMeanRevertingProcess.AppendVector(currentTime, currentOUProcess);

                        previousTime = currentTime;
                        previousOUProcess.Assign(currentOUProcess);
                    }
                }
            }
        }

        /// <summary>
        /// Get vector of survival probabilities or discount factors at time t for maturity time u.
        /// </summary>
        public void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0.0)
            {
                vout.Assign(VectorMath.Exp(-PriceFactor.GetLogFactor(u)));
                return;
            }
            else if (fNormalisationCoefficient == 0.0) // no risk factors.
            {
                vout.Assign(Math.Exp(-MeanRate(t, u, PriceFactor, Drift_Model)));
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector factor = cache.Get();
                double vol = fVol[u - t];

                if (fAlpha > 0.0 && fMeanRevertingProcess != null)
                {
                    // GOU process used the cached mean reverting process path
                    double normalisedVol = vol / fNormalisationCoefficient;
                    factor.Assign(-0.25 * vol * vol / fAlpha * (1.0 - Math.Exp(-2.0 * fAlpha * t)) + normalisedVol * fMeanRevertingProcess[t]);
                    factor.AssignExp(factor);
                }
                else
                {
                    // no mean reversion is lognormal diffusion
                    GBMStochasticFactor(factor, t, fRoundedWeights, fProcesses, fIndependent, fRoundedEpsilon, fNormalisationCoefficient, vol, 0.5 * vol * vol);
                }

                Vector integralH = cache.Get();
                integralH.Assign(-MeanRate(t, u, PriceFactor, Drift_Model) * factor);
                vout.AssignExp(integralH);
            }
        }

        /// <summary>
        /// Array containing the times where this model is calculated.
        /// </summary>
        public DoubleArray TimeGrid
        {
            get
            {
                return fMeanRevertingProcess.X;
            }
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public void Validate(ErrorList errors, string key)
        {
            MultiFactorModelHelper.ValidateMultiFactorWeights(errors, fWeights, Idiosyncratic_Weight, Significance_Threshold, key);
        }
    }

    /// <summary>
    /// Multi-GOU model for interest rates.
    /// </summary>
    /// <remarks>
    /// We store an instance of <see cref="MultiGOUModel"/> and pass all the work over to that.
    /// </remarks>
    [Serializable,
    DisplayName("Multi-Factor GOU Interest Rate Model")]
    public class MultiGOUInterestRateModel : InterestRateModel, IMultiGOUModel, IMultiFactorModelParameters, ICorrelatedNormalCoefficients
    {
        private readonly MultiGOUModel fUnderlyingModel = new MultiGOUModel();

        /// <summary>
        /// The mean reversion speed.
        /// </summary>
        public double Mean_Reversion_Speed
        {
            get
            {
                return fUnderlyingModel.Mean_Reversion_Speed;
            }
            set
            {
                fUnderlyingModel.Mean_Reversion_Speed = value;
            }
        }

        /// <summary>
        /// The volatility curve.
        /// </summary>
        public RateCurve Vol
        {
            get
            {
                return fUnderlyingModel.Vol;
            }
            set
            {
                fUnderlyingModel.Vol = value;
            }
        }

        /// <summary>
        /// A list of factor weights.
        /// </summary>
        public FactorWeightList Weights
        {
            get
            {
                return fUnderlyingModel.Weights;
            }
            set
            {
                fUnderlyingModel.Weights = value;
            }
        }

        /// <summary>
        /// The significance threshold.
        /// </summary>
        public double Significance_Threshold
        {
            get;
            set;
        }

        /// <summary>
        /// The weight of the idiosynchratic factor.
        /// </summary>
        public double Idiosyncratic_Weight
        {
            get
            {
                return fUnderlyingModel.Idiosyncratic_Weight;
            }
            set
            {
                fUnderlyingModel.Idiosyncratic_Weight = value;
            }
        }

        /// <summary>
        /// The type of drift model.
        /// </summary>
        public DriftModel Drift_Model
        {
            get
            {
                return fUnderlyingModel.Drift_Model;
            }
            set
            {
                fUnderlyingModel.Drift_Model = value;
            }
        }

        /// <summary>
        /// Indicates whether we wish to use PCA factors.
        /// </summary>
        public YesNo PCA_Factors
        {
            get
            {
                return fUnderlyingModel.PCA_Factors;
            }
            set
            {
                fUnderlyingModel.PCA_Factors = value;
            }
        }

        /// <inheritdoc />
        public FactorWeightList GetRoundedWeights()
        {
            return fUnderlyingModel.GetRoundedWeights();
        }

        /// <inheritdoc />
        public double GetRoundedEpsilon()
        {
            return fUnderlyingModel.GetRoundedEpsilon();
        }

        /// <inheritdoc />
        public override void SetPriceFactor(IPriceFactor value)
        {
            fUnderlyingModel.PriceFactor = (ICurveBase)value;
        }

        /// <inheritdoc />
        public override IPriceFactor GetPriceFactor()
        {
            return fUnderlyingModel.PriceFactor;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            var obj = (MultiGOUInterestRateModel)to;
            fUnderlyingModel.CopyTo(obj.fUnderlyingModel);
            obj.Significance_Threshold = this.Significance_Threshold;
        }

        /// <inheritdoc />
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fUnderlyingModel.AttachProcesses(riskFactors, fID);
        }

        /// <inheritdoc />
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            fUnderlyingModel.Prepare();
        }

        /// <inheritdoc />
        public override void GetValue(Vector vout, double t, double u)
        {
            fUnderlyingModel.GetValue(vout, t, u);
        }

        /// <summary>
        /// Get vector of discount factors that deflate prices from t back to u using realized interest rates.
        /// </summary>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            TimeGridDeflation(vout, t, u, fUnderlyingModel.TimeGrid);
        }

        /// <inheritdoc />
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);
            fUnderlyingModel.Validate(errors, GetKey());
        }

        /// <inheritdoc />
        public void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            MultiGBMCorrelationHelper.CalculateCoefficients(this, statistics, priceFactorType, modelCorrelatedNormalIndexes, coefficientMatrix);
        }

        /// <inheritdoc />
        public MultiGOUModel GetUnderlyingModel()
        {
            return fUnderlyingModel;
        }
    }

    /// <summary>
    /// Multi-GOU model for survival probabilities.
    /// </summary>
    /// <remarks>
    /// We store an instance of <see cref="MultiGOUModel"/> and pass all the work over to that.
    /// </remarks>
    [Serializable,
    DisplayName("Multi-Factor GOU Hazard Rate Model")]
    public class MultiGOUHazardRateModel : SurvivalProbModel, IMultiGOUModel, IMultiFactorModelParameters, ICorrelatedNormalCoefficients
    {
        private readonly MultiGOUModel fUnderlyingModel = new MultiGOUModel();

        /// <summary>
        /// The mean reversion speed.
        /// </summary>
        public double Mean_Reversion_Speed
        {
            get
            {
                return fUnderlyingModel.Mean_Reversion_Speed;
            }
            set
            {
                fUnderlyingModel.Mean_Reversion_Speed = value;
            }
        }

        /// <summary>
        /// The volatility curve.
        /// </summary>
        public RateCurve Vol
        {
            get
            {
                return fUnderlyingModel.Vol;
            }
            set
            {
                fUnderlyingModel.Vol = value;
            }
        }

        /// <summary>
        /// A list of factor weights.
        /// </summary>
        public FactorWeightList Weights
        {
            get
            {
                return fUnderlyingModel.Weights;
            }
            set
            {
                fUnderlyingModel.Weights = value;
            }
        }

        /// <summary>
        /// The significance threshold.
        /// </summary>
        public double Significance_Threshold
        {
            get;
            set;
        }

        /// <summary>
        /// The weight of the idiosynchratic factor.
        /// </summary>
        public double Idiosyncratic_Weight
        {
            get
            {
                return fUnderlyingModel.Idiosyncratic_Weight;
            }
            set
            {
                fUnderlyingModel.Idiosyncratic_Weight = value;
            }
        }

        /// <summary>
        /// The type of drift model.
        /// </summary>
        public DriftModel Drift_Model
        {
            get
            {
                return fUnderlyingModel.Drift_Model;
            }
            set
            {
                fUnderlyingModel.Drift_Model = value;
            }
        }

        /// <summary>
        /// Indicates whether we wish to use PCA factors.
        /// </summary>
        public YesNo PCA_Factors
        {
            get
            {
                return fUnderlyingModel.PCA_Factors;
            }
            set
            {
                fUnderlyingModel.PCA_Factors = value;
            }
        }

        /// <inheritdoc />
        public FactorWeightList GetRoundedWeights()
        {
            return fUnderlyingModel.GetRoundedWeights();
        }

        /// <inheritdoc />
        public double GetRoundedEpsilon()
        {
            return fUnderlyingModel.GetRoundedEpsilon();
        }

        /// <inheritdoc />
        public override void SetPriceFactor(IPriceFactor value)
        {
            fUnderlyingModel.PriceFactor = (ICurveBase)value;
        }

        /// <inheritdoc />
        public override IPriceFactor GetPriceFactor()
        {
            return fUnderlyingModel.PriceFactor;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            var obj = (MultiGOUHazardRateModel)to;
            fUnderlyingModel.CopyTo(obj.fUnderlyingModel);
            obj.Significance_Threshold = this.Significance_Threshold;
        }

        /// <inheritdoc />
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fUnderlyingModel.AttachProcesses(riskFactors, fID);
        }

        /// <inheritdoc />
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            fUnderlyingModel.Prepare();
        }

        /// <inheritdoc />
        public override void GetValue(Vector vout, double t, double u)
        {
            fUnderlyingModel.GetValue(vout, t, u);
        }

        /// <inheritdoc />
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);
            fUnderlyingModel.Validate(errors, GetKey());
        }

        /// <inheritdoc />
        public void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            MultiGBMCorrelationHelper.CalculateCoefficients(this, statistics, priceFactorType, modelCorrelatedNormalIndexes, coefficientMatrix);
        }

        /// <inheritdoc />
        public MultiGOUModel GetUnderlyingModel()
        {
            return fUnderlyingModel;
        }
    }

    /// <summary>
    /// MultiGBMHazardRateModel.
    /// </summary>
    /// <remarks> 
    /// Multi-factor GBM hazard rate model comprising an exponentialed sum of N
    /// correlated scaled wiener processes and one independent one, with zero drift.
    /// Note that because the underlying processes are correlated, the variance of
    /// their sum is not the sum of their variances and so the drift adjustment is
    /// made in the model rather than using lognormal diffusion processes.
    /// </remarks>    
    [Serializable,
    DisplayName("Multi-Factor GBM Hazard Rate Model")]
    public class MultiGBMHazardRateModel : SurvivalProbModel, IMultiFactorModelParameters, ICorrelatedNormalCoefficients
    {
        [NonSerialized]
        protected List<HazardWienerProcess> fProcesses = null;
        [NonSerialized]
        protected HazardWienerProcess fIndependent = null;
        [NonSerialized]
        protected double fNormalisationCoefficient = 1.0;
        protected double fVol = 0.0;
        protected double fEpsilon = 0.0;
        protected double fRoundedEpsilon = 0.0;
        protected FactorWeightList fWeights = new FactorWeightList();
        protected FactorWeightList fRoundedWeights = null;
        protected double fD_V2 = 0.0;

        /// <summary>
        /// Default constructor.
        /// </summary>
        public MultiGBMHazardRateModel()
        {
            Drift_Model = DriftModel.Drift_To_Spot;
            PCA_Factors = YesNo.No;
            Significance_Threshold = CalcUtils.DefaultMinProcessWeight;
        }

        public FactorWeightList Weights
        {
            get { return fWeights; } set { SetWeights(value);                     }
        }

        public double Significance_Threshold
        {
            get;                     set;
        }

        public double Vol
        {
            get { return fVol;     } set { SetVol(value);                         }
        }

        public double Idiosyncratic_Weight
        {
            get { return fEpsilon; } set { fEpsilon = value;                      }
        }

        public DriftModel Drift_Model
        {
            get;                     set;
        }

        public YesNo PCA_Factors
        {
            get;                     set;
        }

        /// <inheritdoc />
        public FactorWeightList GetRoundedWeights()
        {
            return fRoundedWeights;
        }

        /// <inheritdoc />
        public double GetRoundedEpsilon()
        {
            return fRoundedEpsilon;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (MultiGBMHazardRateModel)to;

            // Properties
            obj.Weights = this.Weights;
            obj.Significance_Threshold = this.Significance_Threshold;
            obj.Vol = this.Vol;
            obj.Idiosyncratic_Weight = this.Idiosyncratic_Weight;
            obj.Drift_Model = this.Drift_Model;
            obj.PCA_Factors = this.PCA_Factors;

            // Fields
            obj.fRoundedEpsilon = this.fRoundedEpsilon;
            obj.fRoundedWeights = this.fRoundedWeights;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            MultiFactorModelHelper.GetRoundedWeights(out fRoundedWeights, out fRoundedEpsilon, fWeights, fEpsilon, PCA_Factors == YesNo.Yes, Significance_Threshold);

            fProcesses = new List<HazardWienerProcess>(fRoundedWeights.Count);

            double sumSquaredWeights = 0.0;

            // Set systematic factors
            foreach (var weight in fRoundedWeights)
            {
                HazardWienerProcess process = riskFactors.Register<HazardWienerProcess>(weight.Driver);
                fProcesses.Add(process);
                sumSquaredWeights += weight.Weight * weight.Weight;
            }

            // Set idiosyncratic factor
            if (fRoundedEpsilon != 0.0)
                fIndependent = riskFactors.RegisterIdiosyncratic<HazardWienerProcess>(new FactorID(new string[] { fID.ToString(), "IDIO" }));

            fNormalisationCoefficient = MultiGOUModel.InitialiseWeights(PCA_Factors, sumSquaredWeights, fRoundedEpsilon);
        }

        /// <summary>
        /// Get vector of survival probability at time t for maturity time u.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0.0)
            {
                vout.Assign(VectorMath.Exp(-fPriceFactor.GetLogFactor(u)));
                return;
            }
            else if (fNormalisationCoefficient == 0.0)
            {
                vout.Assign(Math.Exp(-MultiGOUModel.MeanRate(t, u, fPriceFactor, Drift_Model)));
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector factor = cache.Get();

                MultiGOUModel.GBMStochasticFactor(factor, t, fRoundedWeights, fProcesses, fIndependent, fRoundedEpsilon, fNormalisationCoefficient, fVol, fD_V2);

                Vector integralH = cache.Get();
                integralH.Assign(-MultiGOUModel.MeanRate(t, u, fPriceFactor, Drift_Model) * factor);
                vout.AssignExp(integralH);
            }
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            MultiFactorModelHelper.ValidateMultiFactorWeights(errors, fWeights, Idiosyncratic_Weight, Significance_Threshold, GetKey());
        }

        /// <summary>
        /// ICorrelatedNormalCoefficients implementation.
        /// For each correlated normal in modelCorrelatedNormals, adds a row to coefficientMatrix giving the
        /// coeeficients of that correlated normal with respect the factors in the statistics set.
        /// </summary>
        public virtual void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            MultiGBMCorrelationHelper.CalculateCoefficients(this, statistics, priceFactorType, modelCorrelatedNormalIndexes, coefficientMatrix);
        }

        /// <summary>
        /// Propery accessors for weights.
        /// </summary>
        protected void SetWeights(FactorWeightList value)
        {
            fWeights.Assign(value);
        }

        /// <summary>
        /// Property accessors for vol.
        /// </summary>
        protected void SetVol(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0, string.Format("Attempt to set negative volatility for {0} {1}.", fID, Property.DisplayName(GetType())));

            fVol = Math.Max(value, 0.0);
            fD_V2 = 0.5 * fVol * fVol;
        }
    }

    /// <summary>
    /// RiskFactor : OrnsteinUhlenbeckProcess for asset price model.
    /// </summary>
    [Serializable,
    DisplayName("Asset Price Ornstein Uhlenbeck Process")]
    public class AssetPriceOUProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// GBM Asset Price Model with Mean Reversion.
    /// </summary>
    [Serializable,
    DisplayName("GOU Asset Price Model")]
    public class GOUAssetPriceModel : AssetPriceModel
    {
        [NonSerialized]
        public AssetPriceOUProcess fProcess = null;

        protected double fAlpha = 0.0;
        protected double fSigma = 0.0;

        /// <summary>
        /// Initializes a new instance of the GOUAssetPriceModel class; mainly for setting default values.
        /// </summary>
        public GOUAssetPriceModel()
        {
            // Initialise default values
            Use_Absolute_Theta = YesNo.Yes;
        }

        public double Mu
        {
            get; set;
        }

        public double Theta
        {
            get; set;
        }

        public double Alpha
        {
            get { return fAlpha; } set { SetAlpha(value); }
        }

        public double Sigma
        {
            get { return fSigma; } set { SetSigma(value); }
        }

        public YesNo Use_Absolute_Theta
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GOUAssetPriceModel)to;

            // Properties
            obj.Mu = this.Mu;
            obj.Theta = this.Theta;
            obj.Alpha = this.Alpha;
            obj.Sigma = this.Sigma;
            obj.Use_Absolute_Theta = this.Use_Absolute_Theta;

            // Fields
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess                 = riskFactors.Register<AssetPriceOUProcess>(fID);
            fProcess.Reversion_Speed = fAlpha;
        }

        /// <summary>
        /// Return the value of the path at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (t <= 0.0)
            {
                vout.Assign(fPriceFactor.GetQuotedSpotPrice());
            }
            else
            {
                // Use_Absolute_Theta == YesNo.Yes:
                // log(S(t)) = drift * t + log(S(0)) * Exp(-alpha * t) + theta * [1 - Exp(-alpha * t)] + sigma * Y(t), 
                // where Y(t) is a standard OU process.

                // Use_Absolute_Theta == YesNo.No:
                // S(t) = S(0) * Exp(Z(t)), where Z(t) is an OU process:
                // Z(t) = drift * t + theta * [1 - Exp(-alpha * t)] + sigma * Y(t), where Y(t) is a standard OU process

                using (var cache = Vector.CacheLike(vout))
                {
                    Vector thetaTransformed = cache.Get(Theta);

                    if (Use_Absolute_Theta == YesNo.Yes)
                        thetaTransformed.Add(-VectorMath.Log(fPriceFactor.GetQuotedSpotPrice()));

                    vout.Assign(fPriceFactor.GetQuotedSpotPrice() * VectorMath.Exp(Mu * t + thetaTransformed * (1.0 - Math.Exp(-fAlpha * t)) + fSigma * fProcess.Path()[t]));
                }
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Set the mean reversion rate.
        /// </summary>
        public void SetAlpha(double value)
        {
            if (Math.Abs(value) >= CalcUtils.MinReversionRate)
            {
                fAlpha = value;
            }
            else
            {
                fAlpha = 0.0;
            }

            if (fProcess != null) { fProcess.Reversion_Speed = fAlpha; } // Also set the risk factor parameter
        }

        /// <summary>
        /// Set the volatility.
        /// </summary>
        protected void SetSigma(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0, string.Format("Attempt to set negative volatility for {0} {1}.", fID, Property.DisplayName(GetType())));

            fSigma = Math.Max(value, 0.0);
        }
    }
}