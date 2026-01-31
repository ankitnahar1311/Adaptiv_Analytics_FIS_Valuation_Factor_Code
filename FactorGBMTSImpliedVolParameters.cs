using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Parameters for <see cref="MultiGBMAssetPriceTSModelImplied"/> and and <see cref="GBMAssetPriceTSModelImplied"/>.
    /// </summary>
    [Serializable]
    [DisplayName("GBM Asset Price Term Structure Model Parameters")]
    public class GBMTSImpliedParameters : PriceFactor, IGBMTSModelImpliedParameters
    {
        private readonly VolCurve fVol = new VolCurve();
        private readonly VolCurve fQuantoFXVolatility = new VolCurve();

        private RateCurve fVariance = new RateCurve();              // fVariance(t)     = integral from s=0 to t instantaneousVol(s) * instantaneousVol(s)
        private RateCurve fIntegratedVol = new RateCurve();         // fIntegratedVol(t)= Sqrt(fVariance(t) / t)

        /// <summary>
        /// Initializes a new instance of the <see cref="GBMTSImpliedParameters"/> class.
        /// </summary>
        public GBMTSImpliedParameters()
        {
            fVol.CurveChanged += VolChanged;
        }

        /// <summary>
        /// Asset volatility.
        /// </summary>
        public VolCurve Vol
        {
            get
            {
                return fVol;
            }
            set
            {
                fVol.Assign(value);
            }
        }

        /// <summary>
        /// Quanto FX volatility.
        /// </summary>
        public VolCurve Quanto_FX_Volatility
        {
            get
            {
                return fQuantoFXVolatility;
            }
            set
            {
                fQuantoFXVolatility.Assign(value);
            }
        }

        /// <summary>
        /// Quanto FX correlation.
        /// </summary>
        public double Quanto_FX_Correlation
        {
            get;
            set;
        }

        /// <summary>
        /// Do not use a property for IntegratedVol. It is calculated from Vol and does not need to be 'persisted in/source from' an external source
        /// </summary>
        public RateCurve GetIntegratedVol()
        {
            // This method is called from calculations so do not log any warning messages as they cannot be returned
            // and we do not want to stop the calculation
            if (fIntegratedVol.Count == 0)
                CalculateIntegratedVolAndVariance(new ErrorList());

            return fIntegratedVol;
        }

        /// <summary>
        /// Do not use a property for Variance. It is calculated from Vol and does not need to be 'persisted in/source from' an external source
        /// </summary>
        public RateCurve GetVariance()
        {
            // This method is called from calculations so do not log any warning messages as they cannot be returned
            // and we do not want to stop the calculation
            if (fVariance.Count == 0)
                CalculateIntegratedVolAndVariance(new ErrorList());

            return fVariance;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor target)
        {
            base.CopyTo(target);
            var obj = (GBMTSImpliedParameters)target;

            obj.Vol                   = Vol;
            obj.Quanto_FX_Volatility  = Quanto_FX_Volatility;
            obj.Quanto_FX_Correlation = Quanto_FX_Correlation;

            obj.fIntegratedVol.Assign(fIntegratedVol);
            obj.fVariance.Assign(fVariance);
        }

        /// <inheritdoc />
        public override string[] GetPointIDs()
        {
            var labels = new GenericArray<string>();
            labels.Add("Quanto_FX_Correlation");
            labels.AddRange(DeterministicModelUtils.GetPrefixedPointIDs(Quanto_FX_Volatility, "Quanto_FX_Volatility,"));
            labels.AddRange(DeterministicModelUtils.GetPrefixedPointIDs(Vol, "Vol,"));
            return labels.ToArray();
        }

        /// <inheritdoc />
        public override Vector[] PointValues(Func<Vector> alloc, double t)
        {
            var values = new GenericArray<Vector>();
            values.AddRange(DeterministicModelUtils.ConvertScalarCollectionToVectorArray(alloc, Quanto_FX_Correlation));
            values.AddRange(DeterministicModelUtils.ConvertCurveToVectorArray(alloc, Quanto_FX_Volatility));
            values.AddRange(DeterministicModelUtils.ConvertCurveToVectorArray(alloc, Vol));
            return values.ToArray();
        }

        /// <summary>
        /// Set the integrated Vol and Variance
        /// Check that we can derive a non declining variance from the Vol 
        /// </summary>
        public override void FixUpState(FixupStateLogger logger)
        {
            base.FixUpState(logger);

            ErrorList errors = new ErrorList();
            CalculateIntegratedVolAndVariance(errors);
            logger.AddRange(errors);
        }

        /// <summary>
        /// Returns the pricefactor from <paramref name="priceFactors"/> that the associated model is being used to evolve.
        /// </summary>
        public virtual IAssetPrice GetPriceFactorToEvolve(PriceFactorList priceFactors)
        {
            var finder = CalibrationConfig.FindFactorsForModels(priceFactors);
            PriceFactor result = finder.FindFactorForFactorTypeAndId(typeof(GBMAssetPriceTSModelImplied), fID) ?? finder.FindFactorForFactorTypeAndId(typeof(MultiGBMAssetPriceTSModelImplied), fID);

            if (result == null)
                throw new AnalyticsException(string.Format("Unable to find target price factor to evolve corresponding to {0}", GetKey()));

            return (IAssetPrice)result;
        }

        /// <inheritdoc />
        public override void Validate(ErrorList errors)
        {
            if (Vol.Type == CurveType.Integrated)
            {
                var instantaneousCurve = new RateCurve();
                if (!CurveUtils.MeanCurveToCurve(Vol, instantaneousCurve, true))
                    errors.Add(ErrorLevel.Warning, string.Format("Fixed declining variance in Vol curve for {0}", GetKey()));
            }
        }

        /// <summary>
        /// This method is called when vol is changed.
        /// </summary>
        /// <param name="sender">Vol curve which has changed.</param>
        /// <param name="args">An object that holds event data if anything available.</param>
        private void VolChanged(object sender, EventArgs args)
        {
            // When vol changes, clear cached calculation of integrated vol.
            fIntegratedVol.Clear();
            fVariance.Clear();
        }

        /// <summary>
        /// Use the Vol curve to caluclate the Integrated Vol and Variance curves
        /// </summary>
        private void CalculateIntegratedVolAndVariance(ErrorList error)
        {
            if (Vol.Type == CurveType.Instantaneous)
            {
                CurveUtils.CurveToIntegralAndMeanCurves(Vol, fVariance, fIntegratedVol, true);
            }
            else
            {
                fIntegratedVol.Assign(Vol);
                List<double> decliningPoints;
                if (!CurveUtils.MeanCurveToIntegralCurve(fIntegratedVol, fVariance, true, out decliningPoints))
                {
                    string message = "Declining variance for " + fID + " asset vol curve at points " + string.Join(",", decliningPoints);
                    error.Add(ErrorLevel.Warning, message);
                }
            }
        }
    }
}    