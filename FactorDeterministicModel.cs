using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;
using SunGard.Adaptiv.Core;

namespace SunGard.Adaptiv.Analytics.Models
{
    //==================================== NB ===========================================
    // Deterministic models that are used as stochastic models (i.e. their values are read from the 
    // <Price Models> section of the market data file) have VectorSize == 1. This means that the code 
    // in the GetValue and similar methods in all the models below has to cope with assigning data 
    // with a vector length of 1 to a longer output vector when fUseFirstScenarioForAll == true.
    //===================================================================================
    [Serializable]
    public class ScenarioAssetPrice : AssetPriceModel, IDeterministicModel
    {
        protected VectorCurveFE fCurve; // Evolution of spot price over time

        public VectorCurveFE Curve
        {
            get { CheckInitialized(); return fCurve; }
            set { fCurve = value == null ? null : (VectorCurveFE)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioAssetPrice)to).Curve = Curve;
        }

        public void Initialize(int scenarios, int horizons)
        {
            fCurve = new VectorCurveFE(scenarios, VectorType.Double, sizeHint: horizons);
        }

        public override void GetValue(Vector vout, double t)
        {
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fCurve.VectorSize == 1);
                vout.Assign(fCurve.GetValue(0, t));
            }
            else
            {
                fCurve.GetValue(vout, t);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            Debug.Assert(string.IsNullOrEmpty(point));
            // Being a scalar there are no axis points to worry about.
            Curve.SetValue(t, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            Vector v = Vector.Create(scenarios);
            v.Assign(fPriceFactor.GetQuotedSpotPrice());
            Curve.AppendVector(0.0, v);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(0, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            // We should only ever be setting a single value here.
            Debug.Assert(points.Length <= 1);
            DeterministicModelUtils.SetCurvePoint(Curve, t, absoluteShifts, proportionalShifts);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            fCurve.GetValue(vout, t);
        }

        private void CheckInitialized()
        {
            if (fCurve != null)
                return;
            Initialize(1, 2);
        }
    }

    [Serializable]
    public class ScenarioSpotProcessVol : SpotProcessVolModel, IDeterministicModel
    {
        protected VectorSurface fSurface; // evolution of vol surfaces over time
        protected VectorSurface fATMVolSurface; // evolution of ATMVol curve over time
        protected VectorSurface fSmileSurface; // evolution of Smile curve over time

        public ScenarioSpotProcessVol()
        {
        }

        public ScenarioSpotProcessVol(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
        }

        [DisplayProperties("Moneyness,Time to Expiry,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = (value == null) ? null : (VectorSurface)value.Clone(); }
        }

        [DisplayProperties("Time to Expiry,Horizon")]
        public VectorSurface ATMVolSurface
        {
            get { CheckInitialized(); return fATMVolSurface; }
            set { fATMVolSurface = (value == null) ? null : (VectorSurface)value.Clone(); }
        }

        [DisplayProperties("Moneyness,Horizon")]
        public VectorSurface SmileSurface
        {
            get { CheckInitialized(); return fSmileSurface; }
            set { fSmileSurface = (value == null) ? null : (VectorSurface)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (ScenarioSpotProcessVol)to;

            // Properties
            obj.Surface = Surface;
            obj.ATMVolSurface = ATMVolSurface;
            obj.SmileSurface = SmileSurface;

            // Fields
        }

        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(3, scenarios, VectorType.Double);
            fATMVolSurface = new VectorSurface(2, typeof(VectorCurveFE), ExtrapolationMethod.Flat, scenarios, VectorType.Double);
            fSmileSurface = new VectorSurface(2, typeof(VectorCurveGeneral), ExtrapolationMethod.Flat, scenarios, VectorType.Double);
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (ISpotProcessVol)value;
            base.SetPriceFactor(value);

            if (pf == null)
                return;

            if (pf.GetSurface() != null)
                Surface.SetGetValueMethod(pf.GetSurface().GetValueOverride);

            if (pf.GetAtmVol() != null)
                ATMVolSurface.SetDeterministicGetValueMethod(pf.GetAtmVol().GetValueMethod);

            if (pf.GetSmile() != null)
                SmileSurface.SetDeterministicGetValueMethod(pf.GetSmile().GetValueMethod);
        }

        // Needs to be thread safe for factor decomposition
        public void GetValue(Vector vout, double t, Vector spot, Vector K, double Expiry)
        {
            double dT = Expiry - t;

            // some callers require a volatility even when dT is zero
            dT = Math.Max(dT, CalcUtils.MinTime);

            if (K == null || Object.ReferenceEquals(spot, K))
            {
                // ATM volatility
                if (UseSurface())
                {
                    if (fUseFirstScenarioForAll)
                    {
                        Debug.Assert(fSurface.VectorSize == 1);
                        vout.Assign(fSurface.GetDeterministicValue(0, t, fSurface[1.0][dT]));
                    }
                    else
                    {
                        fSurface.GetDeterministicValue(vout, t, fSurface[1.0][dT]);
                    }
                }
                else
                {
                    if (fUseFirstScenarioForAll)
                    {
                        Debug.Assert(fATMVolSurface.VectorSize == 1);
                        vout.Assign(fATMVolSurface.GetDeterministicValue(0, t, fATMVolSurface[dT]));
                    }
                    else
                    {
                        fATMVolSurface.GetDeterministicValue(vout, t, fATMVolSurface[dT]);
                    }
                }
            }
            else
            {
                using (var cache = Vector.CacheLike(spot))
                {
                    Vector moneyness = cache.Get(VectorMath.Max(spot, CalcUtils.MinAssetPrice) / VectorMath.Max(K, CalcUtils.MinAssetPrice));

                    if (UseSurface())
                    {
                        if (fUseFirstScenarioForAll)
                        {
                            Debug.Assert(fSurface.VectorSize == 1);
                            vout.AssignElements(idx => fSurface.GetDeterministicValue(0, t, fSurface[moneyness[idx]][dT]));
                        }
                        else
                        {
                            fSurface.GetDeterministicValue(vout, t, fSurface[moneyness][dT]);
                        }
                    }
                    else
                    {
                        Vector atmVol = cache.Get();
                        Vector m = cache.Get(VectorMath.Log(moneyness) / Math.Sqrt(dT));
                        Vector smile = cache.Get();
                        if (fUseFirstScenarioForAll)
                        {
                            Debug.Assert(fATMVolSurface.VectorSize == 1);
                            atmVol.Assign(fATMVolSurface.GetDeterministicValue(0, t, fATMVolSurface[dT]));
                            smile.AssignElements(idx => fSmileSurface.GetDeterministicValue(0, t, fSmileSurface[m[idx]]));
                        }
                        else
                        {
                            fATMVolSurface.GetDeterministicValue(atmVol, t, fATMVolSurface[dT]);
                            fSmileSurface.GetDeterministicValue(smile, t, fSmileSurface[m]);
                        }

                        vout.Assign(smile * atmVol);
                    }
                }
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Sets the vector value for this model at an arbitrary point on the 
        /// curve or surface for the specified horizon. (There is no requirement
        /// that the point set exists in the base price factor).
        /// </summary>
        public void SetPointValue(double t, string point, Vector value)
        {
            if (UseSurface())
                DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
            else
                DeterministicModelUtils.SetSurfacePoint(fATMVolSurface, t, point, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);

            if (UseSurface())
            {
                fSurface = DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetSurface(), scenarios);
            }
            else
            {
                DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetAtmVol(), fATMVolSurface);
                DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetSmile(), fSmileSurface);
            }
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(UseSurface() ? 2 : 1, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            var vectorSurfaceToUse = UseSurface() ? fSurface : fATMVolSurface;
            DeterministicModelUtils.SetSurfacePoints(vectorSurfaceToUse, t, points, absoluteShifts, proportionalShifts, GetPriceFactor(),
                UseSurface() ? DeterministicModelUtils.fAddMissingHsVarSurfaceShiftPoints : DeterministicModelUtils.fAddMissingHsVarCurveShiftPoints);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            var surface = UseSurface() ? fSurface : fATMVolSurface;
            DeterministicModelUtils.GetSurfacePoint(vout, surface, t, point);
        }

        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }

        private bool UseSurface()
        {
            return fPriceFactor.GetSurface().Count > 0;
        }
    }

    [Serializable]
    public class ScenarioAssetPriceVol : ScenarioSpotProcessVol, IAssetPriceVolModel
    {
        public ScenarioAssetPriceVol()
        {
        }

        public ScenarioAssetPriceVol(int scenarios, int horizons)
            : base(scenarios, horizons)
        {
        }
    }

    [Serializable]
    public class ScenarioFXVol : ScenarioSpotProcessVol, IFXVolModel
    {
        public ScenarioFXVol()
        {
        }

        public ScenarioFXVol(int scenarios, int horizons)
            : base(scenarios, horizons)
        {
        }
    }

    [Serializable]
    public class ScenarioPriceIndex : PriceIndexModel, IDeterministicModel
    {
        protected VectorCurveFE fCurve; // evolution of price index over time

        public VectorCurveFE Curve
        {
            get { CheckInitialized(); return fCurve; }
            set { fCurve = value == null ? null : (VectorCurveFE)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioPriceIndex)to).Curve = Curve;
        }

        public void Initialize(int scenarios, int horizons)
        {
            fCurve = new VectorCurveFE(scenarios, VectorType.Double, sizeHint: horizons);
        }

        public override void GetValue(Vector vout, double t, TDate latestPeriodStartAtBaseDate, TDate periodStart)
        {
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fCurve.VectorSize == 1);
                vout.Assign(fCurve.GetValue(0, t));
            }
            else
            {
                fCurve.GetValue(vout, t);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            Debug.Assert(string.IsNullOrEmpty(point));
            // Being a scalar there are no axis points to worry about.
            Curve.SetValue(t, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            double baseDate = fPriceFactor.GetParent().BaseDate;
            Initialize(scenarios, horizons);
            Vector v = Vector.Create(scenarios);
            v.Assign(fPriceFactor.GetIndex()[baseDate]);
            Curve.AppendVector(0.0, v);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(0, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            // We should only ever be setting a single value here.
            Debug.Assert(points.Length == absoluteShifts.Length && points.Length <= 1);
            DeterministicModelUtils.SetCurvePoint(Curve, t, absoluteShifts, proportionalShifts);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            fCurve.GetValue(vout, t);
        }

        private void CheckInitialized()
        {
            if (fCurve != null)
                return;

            Initialize(1, 2);
        }
    }

    /// <summary>
    /// Deterministic model for price index volatility.
    /// </summary>
    [Serializable]
    public class ScenarioPriceIndexVolatility : PriceIndexVolatilityModel, IPriceIndexVol, IDeterministicModel
    {
        protected const double AtmMoneyness = 1.0;

        protected VectorSurface fSurface; // evolution of vol surfaces over time

        /// <summary>
        /// Initializes a new instance of the <see cref="ScenarioPriceIndexVolatility"/> class.
        /// </summary>
        public ScenarioPriceIndexVolatility()
        {
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="ScenarioPriceIndexVolatility"/> class.
        /// </summary>
        public ScenarioPriceIndexVolatility(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
        }

        /// <summary>
        /// The scenario surface used to set volatility values as a function of simulation time.
        /// </summary>
        [DisplayProperties("Moneyness,Time to Expiry,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = value == null ? null : (VectorSurface)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioPriceIndexVolatility)to).Surface = Surface;
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (IPriceIndexVolatility)value;
            base.SetPriceFactor(pf);

            if (pf == null)
                return;

            Surface.SetGetValueMethod(pf.GetSurface().GetValueOverride);
        }

        /// <summary>
        /// Return the vector of volatility at a given time t for given expiry, tenor and moneyness = growth / strike.
        /// </summary>
        /// <param name="volatility">The desired volatility.</param>
        /// <param name="t">The given time t.</param>
        /// <param name="growth">The inflation growth factor.</param>
        /// <param name="expiry">The time from time t to the option expiry date.</param>
        /// <param name="tenor">The tenor, or time between inflation sampling dates.</param>
        /// <param name="strike">This is a vector to enable future 'sticky strike' functionality. To get an ATM volatility pass null.</param>
        /// <remarks>
        /// Needs to be thread safe for factor decomposition.
        /// </remarks>
        public void GetValue(Vector volatility, double t, Vector growth, Vector strike, double expiry, double tenor)
        {
            // Some callers may require a volatility even when the effective tenor is zero.
            double effectiveTenor = Math.Max(Math.Min(tenor, expiry), CalcUtils.MinTime);

            using (var cache = Vector.CacheLike(volatility))
            {
                Vector moneyness = null;
                if (strike == null || Object.ReferenceEquals(strike, growth))
                    moneyness = cache.Get(AtmMoneyness);
                else
                    moneyness = cache.Get(growth / VectorMath.Max(strike, CalcUtils.SMALL));

                if (fUseFirstScenarioForAll)
                {
                    Debug.Assert(fSurface.VectorSize == 1);
                    volatility.Assign(fSurface.GetDeterministicValue(0, t, fSurface[expiry][effectiveTenor]));
                }
                else
                {
                    fSurface.GetDeterministicValue(volatility, t, fSurface[moneyness][expiry][effectiveTenor]);
                }
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Sets the vector value for this model at an arbitrary point on the 
        /// curve or surface for the specified horizon. (There is no requirement
        /// that the point set exists in the base price factor).
        /// </summary>
        public void SetPointValue(double t, string point, Vector value)
        {
            DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
        }

        /// <summary>
        /// Gets the values from the associated price factor and creates the t=0 horizon from them.
        /// </summary>
        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            fSurface = DeterministicModelUtils.LoadBaseValues(fPriceFactor.Surface, scenarios);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(3, subtype, id, points, messageLogger);
        }

        /// <summary>
        /// Sets the scalar value for this model at all points on the curve or surface
        /// for the specified horizon.
        /// </summary>
        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            DeterministicModelUtils.SetSurfacePoints(fSurface, t, points, absoluteShifts, proportionalShifts, GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarSurfaceShiftPoints);
        }

        /// <summary>
        /// Called after setting point values for a scenario. May be overridden to assure
        /// compliance with certain rules (e.g. interest rates are floored at zero).
        /// </summary>
        /// <param name="errors"><see cref="ErrorList"/>, to which information about changes to the state of the model will be appended.</param>
        public void FixUpState(ErrorList errors)
        {
        }

        /// <summary>
        /// Initialize the model for the specified number of scenarios and horizons.
        /// </summary>
        /// <param name="scenarios">Number of scenarios to hold in the model.</param>
        /// <param name="horizons">Initial number of horizons to allocate.</param>
        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(4, scenarios, VectorType.Double);
        }

        /// <summary>
        /// Gets the scalar value for this model at an arbitrary point on the curve or
        /// surface for the specified horizon.
        /// </summary>
        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetSurfacePoint(vout, fSurface, t, point);
        }

        /// <summary>
        /// Initialize the scenario surface only if not yet initialized.
        /// </summary>
        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }
    }

    [Serializable]
    public class ScenarioForwardPrice : ForwardPriceModel, IDeterministicModel
    {
        protected VectorSurface fSurface; // evolution of forward price curve over time

        [DisplayProperties("Maturity,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = value == null ? null : (VectorSurface)value.Clone(); }
        }

        private TDate BaseDate
        {
            get
            {
                if (fPriceFactor.Fixings.Count == 0)
                    return fParent.BaseDate;

                var priceDate = DateTime.FromOADate(fPriceFactor.Fixings.GetByDate(fParent.BaseDate).Price_Date);
                return DateAdjuster.Add(priceDate, Roll.OneMonth, -1, null, false, DateAdjustmentMethod.None, true);
            }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioForwardPrice)to).Surface = Surface;
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (ForwardPrice)value;
            base.SetPriceFactor(pf);

            if (pf == null)
                return;

            Surface.SetDeterministicGetValueMethod(pf.Curve.GetValueMethod);
        }

        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(2, typeof(VectorCurveFlatLeft), ExtrapolationMethod.Flat, scenarios, VectorType.Double);
        }

        // Price at u from curve as at t
        public override void GetValue(Vector vout, double t, TDate u)
        {
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fSurface.VectorSize == 1);
                vout.Assign(fSurface.GetDeterministicValue(0, t, fSurface[u]));
            }
            else
            {
                fSurface.GetDeterministicValue(vout, t, fSurface[u]);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            DeterministicModelUtils.LoadBaseValues(fPriceFactor.Curve, fSurface);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(1, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            Debug.Assert(fParent != null);
            Debug.Assert(fPriceFactor != null);

            // Set the values on the specified points, given the base date.
            DeterministicModelUtils.SetSurfacePoints(fSurface, t, points, absoluteShifts, proportionalShifts, BaseDate,
                GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarCurveShiftPoints);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetSurfacePoint(vout, fSurface, t, point, BaseDate);
        }

        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }
    }

    [Serializable]
    public class ScenarioInterestRate : InterestRateModel, IDeterministicModel
    {
        protected VectorSurface fSurface; // evolution of forward price curve over time

        public ScenarioInterestRate()
        {
        }

        public ScenarioInterestRate(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
        }

        [DisplayProperties("Tenor,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = value == null ? null : (VectorSurface)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioInterestRate)to).Surface = Surface;
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (IRateBase)value;
            base.SetPriceFactor(pf);

            if (pf == null || fSurface == null)
                return;

            // Initialize may have created a surface with the wrong CurveType because the price factor wasn't set.
            // Now that the price factor is known, detect that and fix it.
            var targetType = GetCurveType();
            if (fSurface.CurveType != targetType)
            {
                var oldSurface = fSurface;
                Initialize(fSurface.VectorSize, fSurface.X.Count);
                fSurface.Assign(oldSurface);
            }

            fSurface.SetDeterministicGetValueMethod(pf.Curve.GetValueMethod);
        }

        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(2, GetCurveType(), ExtrapolationMethod.Flat, scenarios, VectorType.Double);
        }

        public override void GetValue(Vector vout, double t, double u)
        {
            double uMinusT = u - t;
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fSurface.VectorSize == 1);
                double rate = fSurface.GetDeterministicValue(0, t, fSurface[uMinusT]);
                vout.Assign(Math.Exp(-rate * uMinusT));
            }
            else
            {
                fSurface.GetDeterministicValue(vout, t, fSurface[uMinusT]);
                vout.Assign(VectorMath.Exp(vout * -uMinusT));
            }
        }

        /// <summary>
        /// Use the default deflator.
        /// </summary>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            TimeGridDeflation(vout, t, u, fSurface.X);
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Sets the scalar value for this model at an arbitrary point on the 
        /// curve or surface for the specified horizon. (There is no requirement
        /// that the point set exists in the base price factor).
        /// </summary>
        public void SetPointValue(double t, string point, Vector value)
        {
            DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetVectorCurve(), fSurface);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(1, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            DeterministicModelUtils.SetSurfacePoints(fSurface, t, points, absoluteShifts, proportionalShifts,
                GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarCurveShiftPoints);
        }

        public void FixUpState(ErrorList errors)
        {
            var interestRate = fPriceFactor as InterestRate;
            if (interestRate != null)
            {
                // Fixing this up depends on the values of the parent, if one exists. In that case, try to fix up the parent's model first (only if it's an IDeterministicModel).
                if (interestRate.GetParentCurve() != null)
                {
                    IDeterministicModel parentModel = interestRate.GetParentCurve().GetPriceModel() as IDeterministicModel;
                    if (parentModel != null)
                        parentModel.FixUpState(errors);
                }

                // If a floor value has been defined on the InterestRate factor, floor each of the curves the surface is made up of
                if (interestRate.Floor.Exists)
                {
                    int horizonCount = fSurface.X.Count;
                    DoubleCurve floored = new DoubleCurve();

                    // Loop over horizons and scenarios flooring each of the rate curves
                    for (int i = 0; i < horizonCount; ++i)
                    {
                        var cv = fSurface.Y[i].Curve;

                        // Get the rates taking into account the parent curves
                        VectorCurve rateSum;
                        if (interestRate.GetParentCurve() == null)
                            rateSum = cv;
                        else
                            rateSum = interestRate.ZeroRates(cv, fSurface.X[i]);

                        for (int scen = 0; scen < fSurface.VectorSize; ++scen)
                        {
                            DoubleCurve original = rateSum.DoubleSlice(scen);

                            // Work out the floored rates
                            floored.Assign(original);
                            bool hasValueChanged = interestRate.FloorForwardCurve(floored, interestRate, true, string.Format("{0} at horizon {1} in scenario {2}", interestRate.GetKey(), i, fParent.fStartElement + scen), errors);

                            if (hasValueChanged)
                            {
                                if (interestRate.GetParentCurve() == null)
                                {
                                    // Take the floored rates directly
                                    cv.InsertCurve(floored, scen);
                                }
                                else
                                {
                                    // Adjust the spreads by the difference between the floored and original rates
                                    DoubleCurve curve = cv.DoubleSlice(scen);
                                    curve.Add(floored);
                                    curve.Add(original, -1.0F);
                                    cv.InsertCurve(curve, scen);
                                }
                            }
                        }
                    }
                }
            }
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetSurfacePoint(vout, fSurface, t, point);
        }

        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }

        private Type GetCurveType()
        {
            var pf = (IRateBase)GetPriceFactor();
            return pf != null && pf.Curve.GetType() == typeof(ReciprocalCurve) ? typeof(VectorCurveReciprocalFE) : typeof(VectorCurveFE);
        }
    }

    [Serializable]
    public class ScenarioInflationRate : ScenarioInterestRate, IDeterministicModel
    {
        public ScenarioInflationRate()
        {
        }

        public ScenarioInflationRate(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioInflationRate)to).Surface = Surface;
        }

        public override void GetValue(Vector vout, double t, double u)
        {
            base.GetValue(vout, t, u);
            vout.AssignInv(vout);
        }

        /// <summary>
        /// Use the default deflator.
        /// </summary>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            base.GetDeflator(vout, t, u);
            vout.AssignInv(vout);
        }

        new public void FixUpState(ErrorList errors)
        {
            var inflationRate = fPriceFactor as IInflationRate;
            if (inflationRate != null && inflationRate.GetParentCurve() != null)
            {
                var parentModel = inflationRate.GetParentCurve().GetPriceModel() as IDeterministicModel;
                if (parentModel != null)
                    parentModel.FixUpState(errors);
            }
        }
    }

    [Serializable]
    public abstract class ScenarioInterestVol : InterestVolModel, IDeterministicModel, IInterestVolModel
    {
        protected VectorSurface fSurface; // evolution of vol surfaces over time

        [DisplayProperties("Moneyness,Maturity,Tenor,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = value == null ? null : (VectorSurface)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioInterestVol)to).Surface = Surface;
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (IInterestVol)value;
            base.SetPriceFactor(pf);

            if (pf == null)
                return;

            Surface.SetGetValueMethod(pf.GetSurface().GetValueOverride);
        }

        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(4, scenarios, VectorType.Double);
        }

        public void GetValue(Vector vout, double t, Vector forwardRate, Vector strike, double tExpiry, Vector tenor)
        {
            if (strike == null || Object.ReferenceEquals(forwardRate, strike))
            {
                // ATM volatility
                if (fUseFirstScenarioForAll)
                {
                    Debug.Assert(fSurface.VectorSize == 1);
                    vout.Assign(fSurface.GetDeterministicValue(0, t, fSurface[0.0][tExpiry - t][tenor]));
                }
                else
                {
                    fSurface.GetDeterministicValue(vout, t, fSurface[0.0][tExpiry - t][tenor]);
                }
            }
            else
            {
                using (var cache = Vector.CacheLike(vout))
                {
                    Vector moneyness = cache.Get(forwardRate - strike);
                    if (fUseFirstScenarioForAll)
                    {
                        Debug.Assert(fSurface.VectorSize == 1);
                        vout.AssignElements(idx => fSurface.GetDeterministicValue(0, t, fSurface[moneyness[idx]][tExpiry - t][tenor]));
                    }
                    else
                    {
                        fSurface.GetDeterministicValue(vout, t, fSurface[moneyness][tExpiry - t][tenor]);
                    }
                }
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            fSurface = DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetVectorSurface(), scenarios);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(3, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            DeterministicModelUtils.SetSurfacePoints(fSurface, t, points, absoluteShifts, proportionalShifts,
                GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarSurfaceShiftPoints);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetSurfacePoint(vout, fSurface, t, point);
        }

        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }
    }

    [Serializable]
    public class ScenarioInterestRateVol : ScenarioInterestVol, IInterestRateVolModel
    {
    }

    [Serializable]
    public class ScenarioInterestYieldVol : ScenarioInterestVol, IInterestYieldVolModel
    {
    }

    /// <summary>
    /// Concrete interest volatility model for CDS spreads.
    /// </summary>
    [Serializable]
    public class ScenarioCDSSpreadVol : ScenarioInterestVol, ICDSSpreadVolModel
    {
    }

    /// <summary>
    /// Model for CMS rate correlations.
    /// </summary>
    [Serializable]
    public class ScenarioCMSRateCorrelations : CMSRateCorrelationsModel
    {
        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }
    }

    /// <summary>
    /// Model representing the Forward Price Correlations.
    /// </summary>
    [Serializable]
    public class ScenarioForwardPriceCorrelations : ForwardPriceCorrelationsModel
    {
        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }
    }

    [Serializable]
    public class ScenarioForwardPriceVol : ForwardPriceVolModel, IDeterministicModel, IForwardPriceVolModel
    {
        protected VectorSurface fSurface; // evolution of vol surfaces over time

        [DisplayProperties("TimeToDelivery,TimeToExpiry,Moneyness,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = value == null ? null : (VectorSurface)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioForwardPriceVol)to).Surface = Surface;
        }

        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(4, scenarios, VectorType.Double);
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (IForwardPriceVol)value;
            base.SetPriceFactor(value);

            if (pf == null)
                return;

            Surface.SetGetValueMethod(pf.GetSurface().GetValueOverride);
        }

        public void GetValue(Vector vout, double t, double tSample, double tPrice, Vector M)
        {
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fSurface.VectorSize == 1);
                vout.AssignElements(idx => fSurface.GetDeterministicValue(0, t, fSurface[tPrice - t][tSample - t][M[idx]]));
            }
            else
            {
                fSurface.GetDeterministicValue(vout, t, fSurface[tPrice - t][tSample - t][M]);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            fSurface = DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetSurface(), scenarios);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(3, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            DeterministicModelUtils.SetSurfacePoints(fSurface, t, points, absoluteShifts, proportionalShifts,
                GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarSurfaceShiftPoints);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetSurfacePoint(vout, fSurface, t, point);
        }

        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }
    }

    [Serializable]
    public class ScenarioSurvivalProb : SurvivalProbModel, IDeterministicModel
    {
        protected VectorSurface fSurface; // evolution of probability curves over time

        [DisplayProperties("Time,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = value == null ? null : (VectorSurface)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioSurvivalProb)to).Surface = Surface;
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (ISurvivalProb)value;
            base.SetPriceFactor(pf);

            if (pf == null)
                return;

            Surface.SetDeterministicGetValueMethod(pf.Curve.GetValueMethod);
        }

        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(2, typeof(VectorCurveGeneral), ExtrapolationMethod.Flat, scenarios, VectorType.Double);
        }

        public override void GetValue(Vector vout, double t, double u)
        {
            double uMinusT = u - t;
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fSurface.VectorSize == 1);
                double rate = fSurface[uMinusT][t].Get(0);
                vout.Assign(Math.Exp(-rate));
            }
            else
            {
                fSurface[uMinusT][t].Get(vout);
                vout.Assign(VectorMath.Exp(-vout));
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetVectorCurve(), fSurface);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(1, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            DeterministicModelUtils.SetSurfacePoints(fSurface, t, points, absoluteShifts, proportionalShifts, GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarCurveShiftPoints);
        }

        public void FixUpState(ErrorList errors)
        {
            if (fSurface == null)
                return;

            // Ensure that the probabilities for each scenario are monotonic
            // increasing over time, so that are curve is a valid probability
            // curve.
            int horizonCount = fSurface.X.Count;
            for (int horizon = 0; horizon < horizonCount; ++horizon)
            {
                var cv = fSurface.Y[horizon].Curve;

                var pointCount = cv.X.Count;
                for (int point = 1; point < pointCount; ++point)
                {
                    var previousPoints = cv.Y[point - 1];
                    var currentPoints = cv.Y[point];

                    var length = currentPoints.Count;
                    bool allIncreasing = true;
                    for (int i = 0; i < length && allIncreasing; ++i)
                    {
                        allIncreasing = (previousPoints[i] < currentPoints[i]);
                    }

                    if (!allIncreasing)
                    {
                        var message = String.Format(CultureInfo.InvariantCulture,
                            "{0} Survival Probability curve adjusted to avoid negative hazard rates.",
                            fPriceFactor.GetID());
                        errors.Add(ErrorLevel.Info, message);
                        currentPoints.AssignMax(currentPoints, previousPoints);
                    }
                }
            }
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetSurfacePoint(vout, fSurface, t, point);
        }

        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }
    }

    [Serializable]
    public class ScenarioCorrelation : CorrelationModel, IDeterministicModel
    {
        public VectorCurveFE Curve
        {
            get { CheckInitialized(); return fCurve; }
            set { fCurve = value == null ? null : (VectorCurveFE)value.Clone(); }
        }

        // Evolution of correlation over time
        protected VectorCurveFE fCurve;

        public ScenarioCorrelation()
        {
        }

        public void Initialize(int scenarios, int horizons)
        {
            fCurve = new VectorCurveFE(scenarios, VectorType.Double, sizeHint: horizons);
        }

        private void CheckInitialized()
        {
            if (fCurve != null)
                return;

            Initialize(1, 2);
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioCorrelation)to).Curve = Curve;
        }

        public override void GetValue(Vector vout, double t)
        {
            if (vout.Count == fCurve.VectorSize)
                fCurve.GetValue(vout, t);
            else
            {
                Debug.Assert(fCurve.VectorSize == 1);
                vout.Assign(fCurve.GetValue(0, t));
            }
        }

        #region IDeterministicModel Members

        public void SetPointValue(double t, string point, Vector value)
        {
            Debug.Assert(string.IsNullOrEmpty(point));
            // Being a scalar there are no axis points to worry about.
            Curve.SetValue(t, value);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            // TO DO: Make this check instead of assuming everything is valid.
            return points;
        }

        /// <inheritdoc />
        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetCurvePoint(vout, Curve, t);
        }

        /// <inheritdoc />
        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            Vector v = Vector.Create(scenarios);
            v.Assign(fPriceFactor.Value);
            Curve.AppendVector(0.0, v);
        }

        /// <inheritdoc />
        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            DeterministicModelUtils.SetCurvePoint(Curve, t, absoluteShifts, proportionalShifts);
        }

        /// <inheritdoc />
        public void FixUpState(ErrorList errors)
        {
        }

        #endregion
    }
    [Serializable]
    public class ScenarioRecoveryRate : RecoveryRateModel, IDeterministicModel
    {
        protected VectorCurveFE fCurve; // Evolution of correlation over time

        public VectorCurveFE Curve
        {
            get { CheckInitialized(); return fCurve; }
            set { fCurve = value == null ? null : (VectorCurveFE)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioRecoveryRate)to).Curve = Curve;
        }

        public void Initialize(int scenarios, int horizons)
        {
            fCurve = new VectorCurveFE(scenarios, VectorType.Double, sizeHint: horizons);
        }

        public override void GetValue(Vector vout, double t)
        {
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fCurve.VectorSize == 1);
                vout.Assign(fCurve.GetValue(0, t));
            }
            else
            {
                fCurve.GetValue(vout, t);
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            Debug.Assert(string.IsNullOrEmpty(point));
            // Being a scalar there are no axis points to worry about.
            Curve.SetValue(t, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            Vector v = Vector.Create(scenarios);
            v.Assign(fPriceFactor.Rate);
            Curve.AppendVector(0.0, v);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(0, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            // We should only ever be setting a single value here.
            Debug.Assert(points.Length == absoluteShifts.Length && points.Length <= 1);
            DeterministicModelUtils.SetCurvePoint(Curve, t, absoluteShifts, proportionalShifts);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetCurvePoint(vout, fCurve, t);
        }

        private void CheckInitialized()
        {
            if (fCurve != null)
                return;

            Initialize(1, 2);
        }
    }

    [Serializable]
    public class ScenarioExpectedLoss : ExpectedLossModel, IDeterministicModel
    {
        protected VectorSurface fSurface; // evolution of loss surface over time

        [DisplayProperties("Time to Maturity,Detachment,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = value == null ? null : (VectorSurface)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioExpectedLoss)to).Surface = Surface;
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (IExpectedLoss)value;
            base.SetPriceFactor(pf);

            if (pf == null)
                return;

            Surface.SetGetValueMethod(pf.GetLossRate().GetValueOverride);
        }

        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(3, scenarios, VectorType.Double);
        }

        public override void GetValue(Vector vout, double t, double T, Vector D)
        {
            double dT = T - t;
            //Expected loss price factor has: return 1 - Math.Exp(-fLossRate.GetValue(new float[] { (float)dT, (float)Dadj }) * dT);
            fSurface.GetDeterministicValue(vout, t, fSurface[dT][D]);
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fSurface.VectorSize == 1);
                vout.Assign(1 - Math.Exp(-vout[0] * dT));
            }
            else
            {
                vout.Assign(1 - VectorMath.Exp(-vout * dT));
            }
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            fSurface = DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetLossRate(), scenarios);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(2, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            DeterministicModelUtils.SetSurfacePoints(fSurface, t, points, absoluteShifts, proportionalShifts,
                GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarSurfaceShiftPoints);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetSurfacePoint(vout, fSurface, t, point);
        }

        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }
    }

    [Serializable]
    public class ScenarioRealizedLoss : RealizedLossModel, IDeterministicModel
    {
        protected VectorCurveFE fCurve; // Evolution of realized defaults over time

        public VectorCurveFE Curve
        {
            get { CheckInitialized(); return fCurve; }
            set { fCurve = value == null ? null : (VectorCurveFE)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioRealizedLoss)to).Curve = Curve;
        }

        public void Initialize(int scenarios, int horizons)
        {
            fCurve = new VectorCurveFE(scenarios, VectorType.Double, sizeHint: horizons);
        }

        public void CheckInitialized()
        {
            if (fCurve != null)
                return;

            Initialize(1, 2);
        }

        public override void GetValue(Vector vout, double t)
        {
            // RealizedLoss price factor has: fRealizedDefaults * (1 - fRealizedRecovery) / fPoolSize;
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fCurve.VectorSize == 1);
                vout.Assign(fCurve.GetValue(0, t) * (1 - fPriceFactor.GetRealizedRecovery()) / fPriceFactor.GetPoolSize());
            }
            else
            {
                vout.Assign(fCurve[t] * (1 - fPriceFactor.GetRealizedRecovery()) / fPriceFactor.GetPoolSize());
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            Debug.Assert(string.IsNullOrEmpty(point));
            // Being a scalar there are no axis points to worry about.
            Curve.SetValue(t, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            Vector v = Vector.Create(scenarios);
            v.Assign(fPriceFactor.GetRealizedDefaults());
            Curve.AppendVector(0.0, v);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(0, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            // We should only ever be setting a single value here.
            Debug.Assert(points.Length == absoluteShifts.Length && points.Length <= 1);
            DeterministicModelUtils.SetCurvePoint(Curve, t, absoluteShifts, proportionalShifts);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetCurvePoint(vout, fCurve, t);
        }
    }

    /// <summary>
    /// Deterministic model for the LinearGaussMarkov price factor.
    /// </summary>
    /// <remarks>Assumes that Zeta varies with time but Alpha/B remains constant.</remarks>
    [Serializable]
    public class ScenarioLinearGaussMarkov : LinearGaussMarkovModel, IDeterministicModel
    {
        protected VectorSurface fSurface; // evolution of zeta curve over time

        public ScenarioLinearGaussMarkov()
        {
            CheckInitialized();
        }

        [DisplayProperties("Time to Maturity,Horizon")]
        public VectorSurface Surface
        {
            get { CheckInitialized(); return fSurface; }
            set { fSurface = value == null ? null : (VectorSurface)value.Clone(); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            ((ScenarioLinearGaussMarkov)to).Surface = Surface;
        }

        public void Initialize(int scenarios, int horizons)
        {
            fSurface = new VectorSurface(2, typeof(VectorCurveGeneral), ExtrapolationMethod.Flat, scenarios, VectorType.Double);
        }

        /// <summary>
        /// Apply price factor GetValue override method to corresponding model properties.
        /// </summary>
        public override void SetPriceFactor(IPriceFactor value)
        {
            var pf = (LinearGaussMarkovFactor)value;
            base.SetPriceFactor(pf);

            if (pf == null)
                return;

            Surface.SetDeterministicGetValueMethod(pf.Zeta.GetValueMethod);
        }

        public override void GetZeta(Vector vout, double t, double u)
        {
            double uMinusT = u - t;
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fSurface.VectorSize == 1);
                double rate = fSurface.GetDeterministicValue(0, t, fSurface[uMinusT]);
                vout.Assign(rate);
            }
            else
            {
                fSurface.GetDeterministicValue(vout, t, fSurface[uMinusT]);
            }
        }

        public override void GetB(Vector b, double t, double u)
        {
            b.Assign(LGMModelParameters.GetB(u - t, fPriceFactor.B, fPriceFactor.Alpha));
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        public void SetPointValue(double t, string point, Vector value)
        {
            DeterministicModelUtils.SetSurfacePoint(fSurface, t, point, value);
        }

        public void LoadBaseValues(int scenarios, int horizons)
        {
            Initialize(scenarios, horizons);
            DeterministicModelUtils.LoadBaseValues(fPriceFactor.Zeta, fSurface);
        }

        /// <summary>
        /// Return any valid entries from 'points', maintaining the order. Emit warning messages for the invalid entries in points.
        /// </summary>
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            return DeterministicModelUtils.CheckPoints(1, subtype, id, points, messageLogger);
        }

        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            DeterministicModelUtils.SetSurfacePoints(fSurface, t, points, absoluteShifts, proportionalShifts,
                GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarCurveShiftPoints);
        }

        public void FixUpState(ErrorList errors)
        {
        }

        public void GetPointValue(Vector vout, double t, string point)
        {
            DeterministicModelUtils.GetSurfacePoint(vout, fSurface, t, point);
        }

        private void CheckInitialized()
        {
            if (fSurface != null)
                return;

            Initialize(1, 2);
        }
    }

    /// <summary>
    /// Deterministic model for <see cref="HullWhite1FactorModelParameters"/>
    /// </summary>
    [Serializable]
    public sealed class ScenarioHullWhite1FactorModelParameters : HullWhite1FactorModelParametersModelBase, IDeterministicModel
    {
        private VectorCurveFE fAlphaCurve;
        private VectorSurface fSigmaSurface; // evolution of sigma over time

        /// <inheritdoc />
        public void LoadBaseValues(int scenarios, int horizons)
        {
            // Framework doesn't call Initialize, we must do it ourselves here
            Initialize(scenarios, horizons);

            Vector v = Vector.Create(scenarios);
            v.Assign(fPriceFactor.GetAlpha());
            fAlphaCurve.AppendVector(0.0, v);

            DeterministicModelUtils.LoadBaseValues(fPriceFactor.GetSigma(), fSigmaSurface);
        }

        /// <inheritdoc />
        public void Initialize(int scenarios, int horizons)
        {
            fAlphaCurve = new VectorCurveFE(scenarios, VectorType.Double, sizeHint: horizons);
            fSigmaSurface = new VectorSurface(2, typeof(VectorCurveFlatLeft), ExtrapolationMethod.Flat, scenarios, VectorType.Double);
        }

        /// <inheritdoc />
        public string[] CheckPoints(string subtype, FactorID id, string[] points, IMessageLogger messageLogger)
        {
            // for simplicity, only allow Alpha at points[0] (or to be omitted)
            int i = Array.IndexOf(points, "Alpha");

            if (i == 0)
            {
                var sigmaPoints = DeterministicModelUtils.CheckPoints(1, subtype, id, points.Skip(1).ToArray(), messageLogger, prefix: "Sigma,");
                var checkedPoints = new string[sigmaPoints.Length + 1];
                checkedPoints[0] = points[0]; // Alpha
                Array.Copy(sigmaPoints, 0, checkedPoints, 1, sigmaPoints.Length);
                return checkedPoints;
            }

            if (i > 0)
                messageLogger.Add(ErrorLevel.Warning, "Point {0}.{1},Alpha ignored. Move it before other points {0}.{1}.".FormatInvariant(subtype, id));

            return DeterministicModelUtils.CheckPoints(1, subtype, id, points, messageLogger, prefix: "Sigma,");
        }

        /// <inheritdoc />
        public void SetPointValues(double t, string[] points, Vector[] absoluteShifts, Vector[] proportionalShifts)
        {
            if (points[0] == "Alpha")
            {
                DeterministicModelUtils.SetCurvePoint(fAlphaCurve, t, absoluteShifts.Take(1).ToArray(), proportionalShifts.Take(1).ToArray());

                points = points.Skip(1).ToArray();
                absoluteShifts = absoluteShifts.Skip(1).ToArray();
                proportionalShifts = proportionalShifts.Skip(1).ToArray();
            }

            points = points.Select(x => x.ReplaceStart("Sigma,", "")).ToArray();

            DeterministicModelUtils.SetSurfacePoints(fSigmaSurface, t, points, absoluteShifts, proportionalShifts, GetPriceFactor(), DeterministicModelUtils.fAddMissingHsVarCurveShiftPoints);
        }

        /// <inheritdoc />
        public void FixUpState(ErrorList errors)
        {
        }

        void IDeterministicModel.SetPointValue(double t, string point, Vector value)
        {
            throw new NotImplementedException();
        }


        void IDeterministicModel.GetPointValue(Vector vout, double t, string point)
        {
            throw new NotImplementedException();
        }

        /// <inheritdoc />
        public override void GetAlpha(Vector vout, double t)
        {
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fAlphaCurve.VectorSize == 1);
                vout.Assign(fAlphaCurve.GetValue(0, t));
            }
            else
            {
                fAlphaCurve.GetValue(vout, t);
            }
        }

        /// <inheritdoc />
        public override void GetSigma(Vector vout, double t, double u)
        {
            if (fUseFirstScenarioForAll)
            {
                Debug.Assert(fSigmaSurface.VectorSize == 1);
                vout.Assign(fSigmaSurface.GetDeterministicValue(0, t, fSigmaSurface[u]));
            }
            else
            {
                fSigmaSurface.GetDeterministicValue(vout, t, fSigmaSurface[u]);
            }
        }
    }
}