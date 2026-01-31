using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Interface for models that have an explicit drift property.
    /// </summary>
    public interface IModelWithDrift
    {
        /// <summary>
        /// The drift of the model.
        /// </summary>
        VolCurve Drift
        {
            get;
            set;
        }
    }

    /// <summary>
    /// Base class for all GBM Asset Price model with any volatility structure and support risk neutral and real world simulation.
    /// </summary>
    [Serializable]
    public abstract class GBMDriftAndVolTSAssetPriceModel : AssetPriceModel
    {
        [NonSerialized] protected RateCurve fIntegratedDrift; // fIntegratedDrift(t) = 1/t (integral from s=0 to t instantaneousDrift(s))
        [NonSerialized] protected DoubleArray fTimeGrid = null;
        private readonly RateCurve fRiskPremium = new RateCurve();

        [ThreadStatic] private static EphemeralCache<RateVectorCurve> fDriftCache;

        /// <summary>
        /// Asset risk premium.
        /// </summary>
        public RateCurve Risk_Premium
        {
            get
            {
                return fRiskPremium;
            }
            set
            {
                fRiskPremium.Assign(value);
            }
        }

        /// <summary>
        /// Prepare risk neutral time grid.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            if (fDriftCache != null)
                fDriftCache.TryRemove(fPriceFactor.fID.ToString());

            SetTimeGrid();
            SetIntegratedDrift();
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GBMDriftAndVolTSAssetPriceModel)to;
            obj.Risk_Premium = this.Risk_Premium;
        }

        /// <summary>
        /// The risk neutral flag,.
        /// </summary>
        /// <returns></returns>
        public abstract YesNo GetRiskNeutral();

        /// <summary>
        /// The drift curve.
        /// </summary>
        public abstract VolCurve GetDrift();

        /// <summary>
        /// Set the time grid used to compute the quanto correction.
        /// </summary>
        protected abstract void SetTimeGrid();

        /// <summary>
        /// Calculate the risk neutral drift of the model.
        /// </summary>
        protected RateVectorCurve CalculateRiskNeutralDrift(int numScens)
        {
            if (fDriftCache == null || fDriftCache.Scenarios != numScens)
                fDriftCache = new EphemeralCache<RateVectorCurve>(numScens);

            RateVectorCurve riskNeutralDrift;
            if (fDriftCache.Get(fPriceFactor.fID.ToString(), out riskNeutralDrift))
                return riskNeutralDrift;

            if (fTimeGrid == null || fTimeGrid.Count < 1)
                return riskNeutralDrift;

            using (var cache = Vector.Cache(numScens))
            {
                Vector drift = cache.Get(1.0);
                riskNeutralDrift.AppendVector(fTimeGrid[0], drift);

                VectorEngine.For(1, fTimeGrid.Count, i =>
                {
                    drift.MultiplyBy(fPriceFactor.DomesticCurrencyForwardFactor(fTimeGrid[i - 1], fTimeGrid[i]));
                    riskNeutralDrift.AppendVector(fTimeGrid[i], drift);

                    return LoopAction.Continue;
                });
            }

            return riskNeutralDrift;
        }

        /// <summary>
        /// Initialize the integrated drift.
        /// </summary>
        private void SetIntegratedDrift()
        {
            fIntegratedDrift = new RateCurve();
            if (GetRiskNeutral() == YesNo.No)
            {
                var integralCurve = new RateCurve();

                if (GetDrift().Type == CurveType.Instantaneous)
                    CurveUtils.CurveToIntegralAndMeanCurves(GetDrift(), integralCurve, fIntegratedDrift, false);
                else
                    fIntegratedDrift.Assign(GetDrift());
            }
            else
            {
                fIntegratedDrift.Clear();
            }
        }
    }

    /// <summary>
    /// Base class for GBM asset price with vol and drift term structure and support for quanto correction.
    /// </summary>
    [Serializable]
    public abstract class SingleAndMultiFactorGBMAssetPriceTSModelBase : GBMDriftAndVolTSAssetPriceModel
    {
        [NonSerialized] protected DoubleCurveGeneral fIntegratedRiskPremium; // fIntegratedRiskPremium(t) = integral from s=0 to t Risk_Premium(s) * Vol(s)
        [NonSerialized] protected DoubleCurveGeneral fQuantoCorrection;

        // FX rate with foreign currency = base currency and domestic currency == factor currency.
        // For these rates, the quanto correction is automatically applied (see Theory Guide on GBM TS model) and the quanto correction parameters are not used.
        [NonSerialized] protected bool fInvertedBaseFxRate = false;

        protected GBMTSImpliedParameters fImpliedVolParams = new GBMTSImpliedParameters();

        /// <summary>
        /// Prepare deterministic curve.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            // Calculate integral of Risk_Premium(t) * Vol(t)
            ComputeIntegratedRiskPremium(false, null);
            
            var fxRate = fPriceFactor as FxRate;
            string baseCurrency = factors.BaseCcyCode;
            fInvertedBaseFxRate = fxRate != null && fxRate.ForeignCurrency() == baseCurrency && fxRate.DomesticCurrency() != baseCurrency; 

            ComputeQuantoCorrection(false, null);
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            // Check that Vol curve is valid for calculation of integrated risk premium curve
            ComputeIntegratedRiskPremium(true, errors);

            // Check Vol and Quanto_FX_Volatility are valid for calculation of quanto correction
            ComputeQuantoCorrection(true, errors);

            if (GetRiskNeutral() == YesNo.Yes)
            {
                if (fImpliedVolParams.Quanto_FX_Correlation < -1.0 || fImpliedVolParams.Quanto_FX_Correlation > 1.0)
                    errors.Add(ErrorLevel.Error, string.Format("Quanto_FX_Correlation must be between -1 and 1 for {0}", GetKey()));
            }

            if (fImpliedVolParams.Vol.Type == CurveType.Integrated)
            {
                var variance = new RateCurve();
                List<double> decliningPoints;
                if (!CurveUtils.MeanCurveToIntegralCurve(fImpliedVolParams.Vol, variance, true, out decliningPoints))
                    errors.Add(ErrorLevel.Warning, string.Format("Fixed declining variance in Vol curve for {0} at points {1}", GetKey(), string.Join(",", decliningPoints)));
            }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (SingleAndMultiFactorGBMAssetPriceTSModelBase)to;
            fImpliedVolParams.CopyTo(obj.fImpliedVolParams);
        }

        /// <summary>
        /// Returns the volatility curve on the model.
        /// </summary>
        /// <remarks>
        /// The underlying RiskFactor uses this Vol.
        /// </remarks>
        public VolCurve GetVol()
        {
            return fImpliedVolParams.Vol;
        }

        /// <summary>
        /// Returns the integrated vol curve
        /// </summary>
        public RateCurve GetIntegratedVol()
        {
            return fImpliedVolParams.GetIntegratedVol();
        }

        /// <summary>
        /// Returns the variance curve
        /// </summary>
        public RateCurve GetVariance()
        {
            return fImpliedVolParams.GetVariance();
        }

        /// <summary>
        /// Validate properties, fixing any problems.
        /// </summary>
        public override void FixUpState(FixupStateLogger logger)
        {
            var errors = new ErrorList();
            Validate(errors);
            logger.AddRange(errors);
        }

        /// <summary>
        /// Compute the deterministic correction adjustment for risk neutral simulation 
        /// of asset price for currency different from the base currency.
        /// </summary>
        /// <param name="validate">Do validation only.</param>
        private void ComputeQuantoCorrection(bool validate, ErrorList errors)
        {
            if (fImpliedVolParams.Vol.IsZero() ||
                fImpliedVolParams.Quanto_FX_Volatility.IsZero() ||
                fImpliedVolParams.Quanto_FX_Correlation == 0.0)
            {
                return; // correction is zero
            }

            if (fPriceFactor != null && fPriceFactor.fParent != null)
            {
                string baseCurrency = fPriceFactor.fParent.BaseCcyCode;
                var fxRate = fPriceFactor as FxRate;

                if (fPriceFactor.DomesticCurrency() == baseCurrency ||
                    fxRate != null && fxRate.ForeignCurrency() == baseCurrency)
                {
                    return; // no correction required
                }
            }

            RateCurve vol;
            if (fImpliedVolParams.Vol.Type == CurveType.Instantaneous)
            {
                vol = fImpliedVolParams.Vol;
            }
            else
            {
                // Calculate instantaneous curve
                vol = new RateCurve();
                if (!CurveUtils.MeanCurveToCurve(fImpliedVolParams.Vol, vol, true) && validate && errors != null)
                    errors.Add(ErrorLevel.Warning, string.Format("Fixed Vol curve to allow calculation of instantaneous curve for {0}", GetKey()));
            }

            RateCurve quantoFxVol;
            if (fImpliedVolParams.Quanto_FX_Volatility.Type == CurveType.Instantaneous)
            {
                quantoFxVol = fImpliedVolParams.Quanto_FX_Volatility;
            }
            else
            {
                // Calculate instantaneous curve
                quantoFxVol = new RateCurve();
                if (!CurveUtils.MeanCurveToCurve(fImpliedVolParams.Quanto_FX_Volatility, quantoFxVol, true) && validate && errors != null)
                    errors.Add(ErrorLevel.Warning, string.Format("Fixed Quanto_FX_Volatility curve to allow calculation of instantaneous curve for {0}", GetKey()));
            }

            if (validate)
                return;

            // Integral of instantaneous asset volatility * instantaneous fx volatility
            fQuantoCorrection = new DoubleCurveGeneral();
            CurveUtils.Integral(vol, quantoFxVol, 0.0F, fQuantoCorrection);

            // Extend integral curve by 1 year using flat extrapolation of integrand.
            // This ensures that linear extrapolation of the integral curve is the same as flat extrapolation of integrand.
            double tLast = fQuantoCorrection.LastX();
            fQuantoCorrection[tLast + 1.0] = fQuantoCorrection.LastY() + vol[tLast] * quantoFxVol[tLast];

            fQuantoCorrection.MultiplyBy(fImpliedVolParams.Quanto_FX_Correlation);
        }

        /// <summary>
        /// Calculate integral of Risk_Premium(t) * Vol(t).
        /// </summary>
        /// <param name="validate">Do validation only.</param>
        private void ComputeIntegratedRiskPremium(bool validate, ErrorList errors)
        {
            if (GetRiskNeutral() == YesNo.No)
                return;

            fIntegratedRiskPremium = new DoubleCurveGeneral();
            if (Risk_Premium.IsZero() || fImpliedVolParams.Vol.IsZero())
                return;

            RateCurve vol;
            if (fImpliedVolParams.Vol.Type == CurveType.Instantaneous)
            {
                vol = fImpliedVolParams.Vol;
            }
            else
            {
                // Calculate instantaneous curve from integrated curve
                vol = new RateCurve();
                if (!CurveUtils.MeanCurveToCurve(fImpliedVolParams.Vol, vol, true) && validate && errors != null)
                    errors.Add(ErrorLevel.Warning, string.Format("Fixed Vol curve to allow calculation of instantaneous curve for {0}", GetKey()));
            }

            if (validate)
                return;

            CurveUtils.Integral(Risk_Premium, vol, 0.0, fIntegratedRiskPremium);

            // Extend integral curve by 1 year using flat extrapolation of integrand.
            // This ensures that linear extrapolation of the integral curve is the same as flat extrapolation of integrand.
            double tLast = fIntegratedRiskPremium.LastX();
            fIntegratedRiskPremium[tLast + 1.0] = fIntegratedRiskPremium.LastY() + Risk_Premium[tLast] * vol[tLast];
        }
    }

    /// <summary>
    /// Base class for single factor GBM Asset Price model with vol and drift term structure.
    /// </summary>
    [Serializable]
    public abstract class SingleGBMAssetPriceTSModelBase : SingleAndMultiFactorGBMAssetPriceTSModelBase
    {
        [NonSerialized] private LognormalDiffusionTSProcess fProcess = null;

        /// <inheritdoc />
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            base.AttachProcesses(riskFactors);
            fProcess = riskFactors.Register<LognormalDiffusionTSProcess>(fID);

            // We let the risk factor know that we are the owning model.
            // The riskfactor accesses properties from the owning model (e.g. drift and vol)
            fProcess.OwningModel = this;
        }

        /// <summary>
        /// Default method.  Return the value of the path at time t.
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
                if (GetRiskNeutral() == YesNo.Yes)
                {
                    vout.MultiplyBy(CalculateRiskNeutralDrift(vout.Count)[t] * Math.Exp(fIntegratedRiskPremium[t]));
                }

                if (fInvertedBaseFxRate)
                {
                    double variance = LognormalDiffusionTSProcess.Variance(t, fImpliedVolParams.GetVariance(), fImpliedVolParams.GetIntegratedVol());
                    vout.MultiplyBy(Math.Exp(variance));
                }
                else if (fQuantoCorrection != null)
                {
                    vout.MultiplyBy(Math.Exp(-fQuantoCorrection[t]));
                }
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Set up the time grid from the process if not null.
        /// </summary>
        protected override void SetTimeGrid()
        {
            fTimeGrid = fProcess?.Path().X;
        }
    }

    /// <summary>
    /// GBM price model with vol and drift term structure that reads its Vol parameters from an external <see cref="GBMTSImpliedParameters"/> price factor.
    /// The model registers a dependency on this parameters price factor.
    /// </summary>
    [Serializable, DisplayName("GBM Asset Price Term Structure Model (Implied)")]
    public class GBMAssetPriceTSModelImplied : SingleGBMAssetPriceTSModelBase
    {
        /// <inheritdoc />
        public override void RegisterDependent(PriceFactorList priceFactorList)
        {
            base.RegisterDependent(priceFactorList);

            fImpliedVolParams = priceFactorList.Register<GBMTSImpliedParameters>(fID);
        }

        /// <inheritdoc />
        public override VolCurve GetDrift()
        {
            return null;
        }

        /// <inheritdoc />
        public override YesNo GetRiskNeutral()
        {
            return YesNo.Yes;
        }
    }

    /// <summary>
    /// GBM Asset Price model with vol and drift term structure that stores its parameters directly.
    /// </summary>
    [Serializable, DisplayName("GBM Asset Price Term Structure Model")]
    public class GBMAssetPriceTSModel : SingleGBMAssetPriceTSModelBase, IModelWithDrift, IGBMTSModelImpliedParameters
    {
        private readonly VolCurve fDrift = new VolCurve();

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        public GBMAssetPriceTSModel()
        {
            Risk_Neutral_Drift = YesNo.No;
        }

        /// <summary>
        /// Asset volatility.
        /// </summary>
        public VolCurve Vol
        {
            get
            {
                return fImpliedVolParams.Vol;
            }
            set
            {
                fImpliedVolParams.Vol = value;
            }
        }

        /// <summary>
        /// Quanto FX volatility.
        /// </summary>
        public VolCurve Quanto_FX_Volatility
        {
            get
            {
                return fImpliedVolParams.Quanto_FX_Volatility;
            }
            set
            {
                fImpliedVolParams.Quanto_FX_Volatility = value;
            }
        }

        /// <summary>
        /// Quanto FX correlation.
        /// </summary>
        public double Quanto_FX_Correlation
        {
            get
            {
                return fImpliedVolParams.Quanto_FX_Correlation;
            }
            set
            {
                fImpliedVolParams.Quanto_FX_Correlation = value;
            }
        }

        /// <summary>
        /// Asset drift.
        /// </summary>
        public VolCurve Drift
        {
            get
            {
                return fDrift;
            }
            set
            {
                fDrift.Assign(value);
            }
        }

        /// <summary>
        /// Risk Neutral Drift flag.
        /// </summary>
        public YesNo Risk_Neutral_Drift
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (GBMAssetPriceTSModel)to;
            obj.Risk_Neutral_Drift = this.Risk_Neutral_Drift;
            obj.Drift = Drift;
        }

        /// <inheritdoc />
        public override VolCurve GetDrift()
        {
            return Drift;
        }

        /// <inheritdoc />
        public override YesNo GetRiskNeutral()
        {
            return Risk_Neutral_Drift;
        }
    }

    /// <summary>
    /// Multi-factor GBM Asset Price model with vol and drift term structure.
    /// </summary>
    [Serializable]
    public abstract class MultiGBMAssetPriceTSModelBase : SingleAndMultiFactorGBMAssetPriceTSModelBase, ICorrelatedNormalCoefficients
    {
        private readonly FactorWeightList fWeights = new FactorWeightList();

        [ThreadStatic] private static EphemeralCache<RateVectorCurve> fVectorIntegralCache;

        // Idiosyncratic orthogonal process
        [NonSerialized] private RiskFactor fIndependent = null;

        // Sum for all k,l (weight_k * weight_l * corr_kl) + epsilon^2 = fNormalisationCoefficient^2
        [NonSerialized] private double fNormalisationCoefficient = 1.0;

        [NonSerialized] private List<RiskFactor> fProcesses = null;

        private double fRoundedEpsilon = 0.0;
        private FactorWeightList fRoundedWeights = null;

        /// <summary>
        /// Factor weights.
        /// </summary>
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

        /// <summary>
        /// Significance threshold on the weights.
        /// </summary>
        public double Significance_Threshold
        {
            get;
            set;
        }

        /// <summary>
        /// Idiosyncratic weight.
        /// </summary>
        public double Idiosyncratic_Weight
        {
            get;
            set;
        }

        /// <summary>
        /// PCA factors flag.
        /// </summary>
        public YesNo PCA_Factors
        {
            get;
            set;
        }

        /// <summary>
        /// Active factors flag.
        /// </summary>
        public ActiveFactors Active_Factors
        {
            get;
            set;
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

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            var obj = (MultiGBMAssetPriceTSModelBase)to;

            obj.Weights = this.Weights;
            obj.Significance_Threshold = this.Significance_Threshold;
            obj.Idiosyncratic_Weight = this.Idiosyncratic_Weight;
            obj.PCA_Factors = this.PCA_Factors;
            obj.Active_Factors = this.Active_Factors;
            obj.fRoundedEpsilon = this.fRoundedEpsilon;
            obj.fRoundedWeights = this.fRoundedWeights;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            base.AttachProcesses(riskFactors);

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

            // calculate the normalisation coefficient if the weights are not normalised
            if (PCA_Factors == YesNo.Yes)
            {
                // PCA calibration needs normalisation
                sumSquaredWeights += fRoundedEpsilon * fRoundedEpsilon;
                fNormalisationCoefficient = Math.Sqrt(sumSquaredWeights);
            }
            else if (fRoundedWeights.Count == 0 && fRoundedEpsilon == 0.0) 
            {
                // no risk factors
                fNormalisationCoefficient = 0.0;
            }
            else
            {
                // regression calibration produces normalised weights
                fNormalisationCoefficient = 1.0;
            }

            // set the idiosyncratic coefficient
            if (fRoundedEpsilon != 0.0)
                fIndependent = riskFactors.RegisterIdiosyncratic<AssetWienerProcess>(new FactorID(new string[] { fID.ToString(), "IDIO" }));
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
                using (var cache = Vector.CacheLike(vout))
                {
                    if (fNormalisationCoefficient == 0.0)
                    {
                        // fNormalisationCoefficient is zero when all the weights are zero and hence fIntegral[t] will also be zero
                        vout.Assign(fPriceFactor.GetQuotedSpotPrice());
                    }
                    else
                    {
                        Vector diffusionTerm = cache.Get();
                        diffusionTerm.Assign(CalculateVectorIntegral(vout.Count)[t] / fNormalisationCoefficient);

                        if (fQuantoCorrection != null)
                        {
                            diffusionTerm.Add(-fQuantoCorrection[t]);
                        }

                        double variance = LognormalDiffusionTSProcess.Variance(t, fImpliedVolParams.GetVariance(), fImpliedVolParams.GetIntegratedVol());
                        int sign = fInvertedBaseFxRate ? 1 : -1;
                        vout.Assign(fPriceFactor.GetQuotedSpotPrice() * VectorMath.Exp(sign * 0.5 * variance + diffusionTerm));
                    }

                    if (GetRiskNeutral() == YesNo.Yes)
                    {
                        vout.MultiplyBy(CalculateRiskNeutralDrift(vout.Count)[t] * Math.Exp(fIntegratedRiskPremium[t]));
                    }
                    else
                    {
                        vout.MultiplyBy(Math.Exp(fIntegratedDrift[t] * t));
                    }
                }
            }
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            MultiFactorModelHelper.ValidateMultiFactorWeights(errors, Weights, Idiosyncratic_Weight, Significance_Threshold, GetKey());
        }

        /// <inheritdoc />
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            if (fVectorIntegralCache != null)
                fVectorIntegralCache.TryRemove(fPriceFactor.fID.ToString());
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
        /// Set up the time grid from the process if not null.
        /// </summary>
        protected override void SetTimeGrid()
        {
            fTimeGrid = null;
            if (fProcesses != null && fProcesses.Count > 0)
            {
                fTimeGrid = fProcesses[0].Path().X;
            }
        }

        /// <summary>
        /// Calculate the integral of volatility with respect to the weighted sum of the Wiener process increments.
        /// </summary>
        private RateVectorCurve CalculateVectorIntegral(int numScens)
        {
            if (fVectorIntegralCache == null || fVectorIntegralCache.Scenarios != numScens)
                fVectorIntegralCache = new EphemeralCache<RateVectorCurve>(numScens);

            RateVectorCurve vectorIntegral = null;
            if (!fVectorIntegralCache.Get(fPriceFactor.fID.ToString(), out vectorIntegral))
            {
                bool idiosyncratic = fIndependent != null && (Active_Factors == ActiveFactors.All || Active_Factors == ActiveFactors.Idiosyncratic);
                bool general = fProcesses != null && (Active_Factors == ActiveFactors.All || Active_Factors == ActiveFactors.General);

                VectorCurve[] paths = fProcesses.Select(p => p.Path()).ToArray();
                VectorCurve independentPath = idiosyncratic ? fIndependent.Path() : null;

                double t0 = 0.0;
                double variance0 = 0.0;
                vectorIntegral.AppendZeroVector(0.0);

                using (var cache = Vector.Cache(fParent.NumScenarios))
                {
                    Vector wiener0  = cache.GetClear();
                    Vector wiener1  = cache.Get();
                    Vector integral = cache.GetClear();
                    Vector process  = cache.Get();

                    int paths0Count = paths.Length != 0 ? paths[0].Count : 0;
                    for (int i = 0; i < paths0Count; ++i)
                    {
                        double t1 = paths[0].X[i];
                        if (t1 <= 0.0)
                            continue;

                        double variance1 = LognormalDiffusionTSProcess.Variance(t1, fImpliedVolParams.GetVariance(), fImpliedVolParams.GetIntegratedVol());

                        if (variance1 < variance0)
                            throw new AnalyticsException("Declining variance for " + fID + " asset");

                        wiener1.Clear();
                        if (idiosyncratic)
                        {
                            CurveValue(process, independentPath, i, t1);
                            wiener1.AddProduct(fRoundedEpsilon, process);
                        }

                        if (general)
                        {
                            for (int k = 0; k < fProcesses.Count; ++k)
                            {
                                CurveValue(process, paths[k], i, t1);
                                wiener1.AddProduct(fRoundedWeights[k].Weight, process);
                            }
                        }

                        double incrementVol = t1 > t0 ? Math.Sqrt((variance1 - variance0) / (t1 - t0)) : 0.0;
                        integral.AddProduct(incrementVol, wiener1 - wiener0);
                        vectorIntegral.AppendVector(t1, integral);

                        t0 = t1;
                        variance0 = variance1;
                        wiener0.DestructiveAssign(wiener1);
                    }
                }
            }

            return vectorIntegral;
        }

        /// <summary>
        /// Efficient method to obtain curve value.
        /// </summary>
        private void CurveValue(Vector vout, VectorCurve curve, int index, double x)
        {
            if (index < curve.Count && curve.X[index] == x)
            {
                vout.Assign(curve.Y[index]);
            }
            else
            {
                curve.GetValue(vout, x);
            }
        }

        /// <summary>
        /// Set weights of the model.
        /// </summary>
        private void SetWeights(FactorWeightList value)
        {
            fWeights.Assign(value);
        }
    }

    /// <summary>
    /// Multi-Factor GBM Asset Price Model with vol and drift term structure that stores its parameters directly.
    /// </summary>
    [Serializable, DisplayName("Multi-Factor GBM Asset Price Term Structure Model")]
    public class MultiGBMAssetPriceTSModel : MultiGBMAssetPriceTSModelBase, IMultiFactorModelParameters, IModelWithDrift, IGBMTSModelImpliedParameters
    {
        private readonly VolCurve fDrift = new VolCurve();

        /// <summary>
        /// Default constructor.
        /// </summary>
        public MultiGBMAssetPriceTSModel()
        {
            PCA_Factors = YesNo.No;
            Significance_Threshold = CalcUtils.DefaultMinProcessWeight;
            Risk_Neutral_Drift = YesNo.No;
        }

        /// <summary>
        /// Asset volatility.
        /// </summary>
        public VolCurve Vol
        {
            get
            {
                return fImpliedVolParams.Vol;
            }
            set
            {
                fImpliedVolParams.Vol = value;
            }
        }

        /// <summary>
        /// Quanto FX volatility.
        /// </summary>
        public VolCurve Quanto_FX_Volatility
        {
            get
            {
                return fImpliedVolParams.Quanto_FX_Volatility;
            }
            set
            {
                fImpliedVolParams.Quanto_FX_Volatility = value;
            }
        }

        /// <summary>
        /// Quanto FX correlation.
        /// </summary>
        public double Quanto_FX_Correlation
        {
            get
            {
                return fImpliedVolParams.Quanto_FX_Correlation;
            }
            set
            {
                fImpliedVolParams.Quanto_FX_Correlation = value;
            }
        }

        /// <summary>
        /// Asset drift.
        /// </summary>
        public VolCurve Drift
        {
            get
            {
                return fDrift;
            }
            set
            {
                fDrift.Assign(value);
            }
        }

        /// <summary>
        /// Risk Neutral Drift flag.
        /// </summary>
        public YesNo Risk_Neutral_Drift
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            var obj = (MultiGBMAssetPriceTSModel)to;
            obj.Drift = this.Drift;
            obj.Risk_Neutral_Drift = this.Risk_Neutral_Drift;
        }

        /// <inheritdoc />
        public override VolCurve GetDrift()
        {
            return Drift;
        }

        /// <inheritdoc />
        public override YesNo GetRiskNeutral()
        {
            return Risk_Neutral_Drift;
        }
    }

    /// <summary>
    /// Multi-factor GBM Asset Price model with vol and drift term structure that reads its Vol parameters from an external <see cref="GBMTSImpliedParameters"/> price factor.
    /// The model registers a dependency on this parameters price factor.
    /// </summary>
    [Serializable, DisplayName("Multi-Factor GBM Asset Price Term Structure Model (Implied)")]
    public class MultiGBMAssetPriceTSModelImplied : MultiGBMAssetPriceTSModelBase, IMultiFactorModelParameters
    {
        /// <inheritdoc />
        public override void RegisterDependent(PriceFactorList priceFactorList)
        {
            base.RegisterDependent(priceFactorList);

            fImpliedVolParams = priceFactorList.Register<GBMTSImpliedParameters>(fID);
        } 

        /// <inheritdoc />
        public override VolCurve GetDrift()
        {
            return null;
        }

        /// <inheritdoc />
        public override YesNo GetRiskNeutral()
        {
            return YesNo.Yes;
        }
    }

    /// <summary>
    /// Lognormal Diffusion Term Structure risk factor.
    /// </summary>
    /// <remarks>
    /// This is only used by the Single Factor GBM Term-Structure model.
    /// We need to keep this in the Models project because it stores a reference to the owning model.
    /// </remarks>
    [Serializable,
    DisplayName("Lognormal Diffusion Term Structure Process")]
    public class LognormalDiffusionTSProcess : RiskFactor
    {
        // These fields should not be used outside of their respective properties.
        // They are only initalized when the property getters are accessed for the first time.
        private RateCurve fDrift;

        /// <summary>
        /// The model that registered this <see cref="RiskFactor"/>.
        /// </summary>
        /// <remarks>
        /// We maintain a reference to the owning model so that we can query the Vol and Drift values after the model has been stressed.
        /// </remarks>
        public SingleAndMultiFactorGBMAssetPriceTSModelBase OwningModel
        {
            get;
            set;
        }

        /// <summary>
        /// Term structure of volatility.
        /// </summary>
        private RateCurve Vol
        {
            get { return OwningModel.GetIntegratedVol(); }
        }

        /// <summary>
        /// Term structure of drift.
        /// </summary>
        private RateCurve Drift
        {
            get
            {
                // We perform lazy calculation of the Drift to ensure that we get the value AFTER a stress has been applied.
                if (fDrift == null)
                {
                    fDrift = new RateCurve();

                    if (OwningModel.GetRiskNeutral() == YesNo.No)
                    {
                        var integralCurve = new RateCurve();
                        if (OwningModel.GetDrift().Type == CurveType.Instantaneous)
                            CurveUtils.CurveToIntegralAndMeanCurves(OwningModel.GetDrift(), integralCurve, fDrift, false);
                        else
                            fDrift.Assign(OwningModel.GetDrift());
                    }
                }

                return fDrift;
            }
        }

        /// <summary>
        /// The variance curve.
        /// </summary>
        private RateCurve VarianceCurve
        {
            get { return OwningModel.GetVariance(); }
        }

        /// <summary>
        /// Variance of the underlying normal risk factor at time t.
        /// </summary>
        public static double Variance(double t, RateCurve variance, RateCurve integratedVol)
        {
            if (t <= 0.0 || integratedVol.Count == 0)
            {
                return 0.0;
            }
            else if (t <= integratedVol.X[0])
            {
                // Extrapolate using constant vol before start of curve
                return CalcUtils.Sqr(integratedVol.Y[0]) * t;
            }
            else if (t >= integratedVol.LastX())
            {
                // Extrapolate using constant vol after end of curve
                return CalcUtils.Sqr(integratedVol.LastY()) * t;
            }
            else
            {
                // Linear interpolation of variance curve
                return variance[t];
            }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (LognormalDiffusionTSProcess)to;
            obj.OwningModel = this.OwningModel;
        }

        /// <summary>
        /// Generate an asset path stressed by q standard deviations
        ///  q =  0             produces the default path
        ///  q =  NORM_QUANTILE produces the upper bound
        ///  q = -NORM_QUANTILE produces the lower bound
        /// </summary>
        /// <param name="q">Number of standard deviations</param>
        /// <param name="tgi">Time grid</param>
        public override void Stress(VectorCurve path, Vector q, TimeGridIterator tgi)
        {
            path.Clear();

            using (var cache = Vector.CacheLike(q))
            {
                Vector driverVol = cache.Get();

                // valuation classes may need market data for 0 < t < the first valuation horizon, e.g. to estimate a fixing,
                // so ensure that there is a point at t=0 for the interpolation.
                if (tgi.TimeGrid[0] - tgi.TimeGrid.fStartDate > 0.0)
                    path.AppendVector(0.0, cache.Get(1.0));

                tgi.Reset();
                while (tgi.Next())
                {
                    DriverVol(driverVol, tgi.T);
                    path.AppendVector(tgi.T, VectorMath.Exp(Drift[tgi.T] * tgi.T + driverVol * (q - 0.5 * driverVol)));
                }
            }
        }

        /// <summary>
        /// Value of this factors paths at t=0.  
        /// </summary>
        public override void InitialValue(Vector vout)
        {
            vout.Assign(1.0);
        }

        /// <summary>
        /// Evolve the path for a value at time t with a quantile q. dt is the timestep.  
        /// </summary>
        public override void Evolve(VectorCurve path, Vector q, double t, double dt)
        {
            double s = t - dt;
            double dVar = Variance(t, VarianceCurve, Vol) - Variance(s, VarianceCurve, Vol);

            if (dVar < 0)
                throw new AnalyticsException("Declining variance for " + fID.ToString() + " asset");

            path.AppendVector(t, path.LastY() * VectorMath.Exp(Drift[t] * t - Drift[s] * s - 0.5 * dVar + q * Math.Sqrt(dVar)));
        }

        /// <summary>
        /// Standard deviation of the underlying normal risk factor at time t
        /// </summary>
        public override void DriverVol(Vector vout, double t)
        {
            if (t <= 0)
            {
                vout.Assign(0.0);
            }
            else
            {
                vout.Assign(Math.Sqrt(Variance(t, VarianceCurve, Vol)));
            }
        }

        /// <summary>
        /// Mean of log of Path[t]
        /// </summary>
        protected double LogMean(double t)
        {
            if (t <= 0)
            {
                return 0;
            }
            else
            {
                return (Drift[t] - 0.5 * Variance(t, VarianceCurve, Vol));
            }
        }
    }
}
