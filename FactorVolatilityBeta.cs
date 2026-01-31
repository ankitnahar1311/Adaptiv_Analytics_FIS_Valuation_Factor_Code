/// <author>
/// Philip Koop
/// </author>
/// <owner>
/// Philip Koop, Mark Sinclair-McGarvie
/// </owner>
/// <summary>
/// 1-factor geometric Ornstein-Uhlenbeck models for implied volatilities using
/// shared systemic factors.
/// </summary>
using System;
using System.Collections;
using System.Collections.Generic;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// The state variable for the beta asset price volatility model.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Beta Asset Price Volatility Process")]
    public class VolatilityBetaProcess : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Model the implied volatility of a spot price using an exponential Ornstein-Uhlenbeck
    /// process driven by a shared systemic factor and an idiosyncratic factor.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Beta Asset Price Volatility Model")]
    public class BetaAssetPriceVolModel : SimpleSpotProcessVolModel, IAssetPriceVolModel
    {
        public const string ModelName = "VolatilityBeta";
        public const string SystemicNormalName = ModelName + "Systemic";
        public const string IndependentNormalName = ModelName + "Independent";
        public const string RiskFactorName = ModelName;

        protected VolatilityBetaProcess fStateProcess = null;

        [NonSerialized]
        protected CorrelatedNormal fSystemicNormal;
        [NonSerialized]
        protected CorrelatedNormal fIndependentNormal;

        /// <summary>
        /// Systemic weight.
        /// </summary>
        private double fW = 0.0;
        private double fRoundedSystemicWeight = 0.0;

        /// <summary>
        /// Constructor.
        /// </summary>
        public BetaAssetPriceVolModel()
        {
            Systemic_Factor = string.Empty;
            Significance_Threshold = CalcUtils.DefaultMinProcessWeight;
        }

        /// <summary>
        /// The name of the systemic factor.
        /// </summary>
        public string Systemic_Factor
        {
            get; set;
        }

        /// <summary>
        /// The weight of the systemic factor.
        /// </summary>
        public double Systemic_Weight
        {
            get { return fW; } set { SetW(value); }
        }

        /// <summary>
        /// Threshold for rounding factor weights.
        /// </summary>
        public double Significance_Threshold
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (BetaAssetPriceVolModel)to;

            // Properties
            obj.Systemic_Factor = this.Systemic_Factor;
            obj.Systemic_Weight = this.Systemic_Weight;
            obj.Significance_Threshold = this.Significance_Threshold;

            // Fields
            obj.fRoundedSystemicWeight = this.fRoundedSystemicWeight;
        }

        /// <summary>
        /// Validate the model properties.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            if (fRoundedSystemicWeight > 0.0 && string.IsNullOrEmpty(Systemic_Factor))
                errors.Add(ErrorLevel.Error, string.Format("Systemic factor identifier required for {0} {1}.", fID, Property.DisplayName(GetType())));

            MultiFactorModelHelper.ValidateMultiFactorWeights(errors, Systemic_Weight, Significance_Threshold, GetKey());
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            double independentWeight;
            MultiFactorModelHelper.GetRoundedWeights(out fRoundedSystemicWeight, out independentWeight, Systemic_Weight, Significance_Threshold);

            if (fRoundedSystemicWeight > 0.0)
            {
                string idSystemic = SystemicNormalName + FactorID.CodeSeparator + Systemic_Factor;
                fSystemicNormal = riskFactors.RegisterCorrelatedNormal(idSystemic);
            }

            if (independentWeight > 0.0)
            {
                string idIndependent = IndependentNormalName + FactorID.CodeSeparator + fID;
                fIndependentNormal = riskFactors.RegisterCorrelatedNormal(idIndependent, true, false);
            }

            string riskFactorId = RiskFactorName + FactorID.CodeSeparator + fID;
            fStateProcess = riskFactors.RegisterFactor<VolatilityBetaProcess>(riskFactorId);
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);

            if (fStateProcess.AlreadyHasPath())
                return;

            VectorCurve systemicNormals = fSystemicNormal == null ? null : fSystemicNormal.Normals;
            VectorCurve independentNormals = fIndependentNormal == null ? null : fIndependentNormal.Normals;
            PriceFactorList priceFactors = generator.PriceFactors;
            if (priceFactors.NumScenarios < 1)
                return;

            TimeGridIterator scenarioGrid = generator.TimeIterator();
            VectorCurve path = generator.InitialiseRiskFactorPath(fStateProcess);

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                double independentW  = Math.Sqrt(1.0 - fRoundedSystemicWeight * fRoundedSystemicWeight);
                double overMinus2a   = Reversion_Speed == 0.0 ? 0.0 : 0.5 / Reversion_Speed;
                Vector y_t           = cache.GetClear();
                Vector y             = cache.Get();
                Vector temp          = cache.Get();   // required because mixed precision operations betwen vectors are not supported

                // The first scenario grid value is assumed to be zero; assign zero to the path at zero and skip the grid point.
                scenarioGrid.Next();
                int index = 0;
                while (scenarioGrid.Next())
                {
                    double t = scenarioGrid.T;
                    double dt = generator.IsPathDependant ? scenarioGrid.Delta : t;
                    if (generator.IsPathDependant)
                        ++index;

                    double e_adt = Reversion_Speed == 0.0 ? 1.0 : Math.Exp(-Reversion_Speed * dt);
                    double vol   = Math.Sqrt(Reversion_Speed == 0.0 ? dt : (1.0 - Math.Exp(-2.0 * Reversion_Speed * dt)) * overMinus2a);

                    y.Clear();
                    if (systemicNormals != null)
                    {
                        temp.Assign(systemicNormals.Y[index]);
                        y.AddProduct(fRoundedSystemicWeight, temp);
                    }

                    if (independentNormals != null)
                    {
                        temp.Assign(independentNormals.Y[index]);
                        y.AddProduct(independentW, temp);
                    }

                    y.MultiplyBy(vol);
                    y.Add(y_t * e_adt);
                    path.AppendVector(t, y);

                    if (generator.IsPathDependant)
                        y_t.DestructiveAssign(y);
                }
            }
        }

        /// <summary>
        /// Evolved vector of asset price volatilities at time t for tExpiry and strikePrices.
        /// </summary>
        public override void GetValue(Vector volatility, double t, Vector spot, Vector strike, double tExpiry)
        {
            SpotProcessVol.SurfaceValue(volatility, fPriceFactor.GetSurface(), fPriceFactor.GetAtmVol(), fPriceFactor.GetSmile(), t, spot, strike, tExpiry);
            if (t <= 0.0)
                return;

            using (var cache = Vector.CacheLike(volatility))
            {
                Vector longRunMean = cache.Get();
                SpotProcessVol.SurfaceValue(longRunMean, Historical_Surface, Historical_ATM_Vol, Historical_Smile, t, spot, strike, tExpiry);

                Vector processValue = cache.GetClear();
                if (fStateProcess != null)
                    fStateProcess.Path().GetValue(processValue, t);

                SimpleVolModelHelper.EvolveVolatility(volatility, Vol_of_Vol, Reversion_Speed, longRunMean, t, Blend_Method, processValue);
            }
        }

        /// <summary>
        /// Property setter for systemic weight that enforces [0,1].
        /// </summary>
        private void SetW(double value)
        {
            fW = Math.Max(0.0, Math.Min(1.0, value));
        }
    }
}