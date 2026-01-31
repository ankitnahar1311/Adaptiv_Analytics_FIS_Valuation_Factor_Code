using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Interface to be implemented by Hull-White parameters pricefactors.
    /// </summary>
    public interface IHullWhiteModelParameters
    {
        /// <summary>
        /// Returns the <see cref="RateBase"/> that is being evolved using the corresponding Hull-White model.
        /// </summary>
        IRateBase GetPriceFactorToEvolve(PriceFactorList priceFactors);

        /// <summary>
        /// Method to set the quanto parameters.
        /// </summary>
        void SetQuantoProperties(RateCurve value, CurveType curveType, CorrelationHelper correlationHelper);

        /// <summary>
        /// Returns the sigma curves from the Hull-White model parameters.
        /// </summary>
        IEnumerable<RateCurve> GetSigmas();
    }

    /// <summary>
    /// Static class to hold validations for Hull White parameters.
    /// </summary>
    public static class HullWhiteParameterValidation
    {   
        public const double MaxAlphaValue = 15.0;
        public const double MinAlphaValue = 0.0;

        /// <summary>
        /// Checks that volatility is valid.
        /// </summary>
        public static void ValidateVolatility(RateCurve volatility, string volatilityName, ErrorList errors, string factorID)
        {
            if (volatility.Count == 0)
                errors.Add(ErrorLevel.Error, string.Format("{0} curve cannot be empty for {1}", volatilityName, factorID));
        }

        /// <summary>
        /// Checks if mean reversion is valid and returns valid value.
        /// </summary>
        public static double GetValidMeanReversion(double alpha, string alphaName, ErrorList errors, string factorID)
        {
            if (alpha < MinAlphaValue)
            {                
                errors.Add(ErrorLevel.Warning, string.Format("{0} in {1} cannot be less than {2}. Value will be set to {2}", alphaName, factorID, MinAlphaValue));
                return MinAlphaValue;
            }

            if (alpha > MaxAlphaValue)
            {
                errors.Add(ErrorLevel.Warning, string.Format("{0} in {1} cannot be greater than {2}. Value will be set to {2}", alphaName, factorID, MaxAlphaValue));
                return MaxAlphaValue;
            }

            return alpha;
        }

        /// <summary>
        /// Validates a quanto FX volatility.
        /// </summary>
        public static void ValidateQuantoFXVolatility(VolCurve quantoVol, ErrorList errors, string factorID)
        {
            if (quantoVol.Type == CurveType.Integrated && !CurveUtils.MeanCurveToCurve(quantoVol, new RateCurve(), true))
                errors.Add(ErrorLevel.Warning, string.Format("Fixed declining variance in Quanto_FX_Volatility curve for {0}.", factorID));
        }
    }

    /// <summary>
    /// Parameters for <see cref="GaussianHJMModel"/>.
    /// </summary>
    /// <typeparam name="TModel">The type of model that these parameters are for (e.g. 1-Factor or 2-Factor Hull-White).</typeparam>
    [Serializable]
    public abstract class HullWhiteModelParametersBase<TModel> : PriceFactor, IHullWhiteModelParameters
    {
        private readonly VolCurve fQuantoFXVolatility;

        [NonSerialized]
        private RateVectorCurve fQuantoFXVolatilityVec;

        /// <summary>
        /// Initialises a new instance of <see cref="HullWhiteModelParametersBase&lt;TModel&gt;"/>.
        /// </summary>
        protected HullWhiteModelParametersBase()
        {
            fQuantoFXVolatility = new VolCurve();
            fQuantoFXVolatility.CurveChanged += OnCurveModified;
        }

        /// <summary>
        /// The Quanto FX Volatility.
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

        /// <inheritdoc />
        public IRateBase GetPriceFactorToEvolve(PriceFactorList priceFactors)
        {
            var finder = CalibrationConfig.FindFactorsForModels(priceFactors);
            IPriceFactor result = finder.FindFactorForFactorTypeAndId(typeof(TModel), fID);

            if (result == null)
                throw new AnalyticsException(string.Format("Unable to find target price factor to evolve corresponding to {0}", GetKey()));

            return (IRateBase)result;
        }

        /// <summary>
        /// Set QuantoFXVolatility curve.
        /// </summary>
        public virtual void SetQuantoProperties(RateCurve value, CurveType curveType, CorrelationHelper correlationHelper)
        {
            fQuantoFXVolatility.Assign(value);
            fQuantoFXVolatility.Type = curveType;
        }

        /// <summary>
        /// Returns the vector version of the QuantoFXVolatility curve.
        /// </summary>
        public RateVectorCurve GetQuantoFXVolatility()
        {
            fQuantoFXVolatilityVec = VectorCurveFromCurve(fQuantoFXVolatility, fQuantoFXVolatilityVec, "Quanto_FX_Volatility");
            return fQuantoFXVolatilityVec;
        }

        /// <summary>
        /// Returns the sigma curves from the Hull-White model parameters.
        /// </summary>
        public abstract IEnumerable<RateCurve> GetSigmas();

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            var obj = (HullWhiteModelParametersBase<TModel>)to;

            obj.Quanto_FX_Volatility = Quanto_FX_Volatility;
        }

        /// <inheritdoc />
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            HullWhiteParameterValidation.ValidateQuantoFXVolatility(Quanto_FX_Volatility, errors, GetKey());
        }

        /// <summary>
        /// Returns the vector size.
        /// </summary>
        protected virtual int GetVectorSize()
        {
            return NumScenarios;
        }

        /// <summary>
        /// Returns whether the vectors in the vector version of the properties should be tagged for AD.
        /// </summary>
        protected virtual bool ShouldTagVectors()
        {
            return true;
        }

        /// <summary>
        /// Returns vectorValue if that is an up-to-date vector version of scalarValue, and a new such vector if it is not.
        /// </summary>
        protected Vector VectorFromScalar(double scalarValue, Vector vectorValue, string propertyName)
        {
            Vector valueVec = vectorValue;
            int vectorSize = GetVectorSize();
            if (valueVec == null || valueVec.Count != vectorSize)
            {
                bool tagVectors = ShouldTagVectors();
                IAlgorithmicDifferentiationEngine adEngine;
                string jacobianId;
                IJacobian jacobian;
                Vector[] inputVectors;
                if (tagVectors && TryGetJacobian(this, vectorSize, out adEngine, out jacobianId, out jacobian, out inputVectors))
                {
                    valueVec = Vector.Create(vectorSize);
                    valueVec.Assign(scalarValue);

                    SetDerivatives(valueVec, tuple => tuple.PriceFactorType == GetType() && tuple.PriceFactorId == fID.ToCode() && tuple.PropertyName == propertyName && string.IsNullOrEmpty(tuple.Coordinates), jacobian, inputVectors, adEngine);
                }
                else
                {
                    if (tagVectors)
                        valueVec = TaggedVector.TagScalar(vectorSize, scalarValue, new Tag(this.GetKey() + "," + propertyName));
                    else
                        valueVec = ScalarVector.Create(vectorSize, scalarValue);
                }
            }

            return valueVec;
        }

        /// <summary>
        /// Returns vectorCurve if that is an up-to-date vector version of curve, and a new such vector curve if it is not.
        /// </summary>
        protected RateVectorCurve VectorCurveFromCurve(RateCurve curve, RateVectorCurve vectorCurve, string propertyName)
        {
            int vectorSize = GetVectorSize();
            if (vectorCurve == null || vectorCurve.VectorSize != vectorSize)
            {
                bool tagVectors = ShouldTagVectors();
                IAlgorithmicDifferentiationEngine adEngine;
                string jacobianId;
                IJacobian jacobian;
                Vector[] inputVectors;
                if (tagVectors && TryGetJacobian(this, vectorSize, out adEngine, out jacobianId, out jacobian, out inputVectors))
                {
                    vectorCurve = new RateVectorCurve(vectorSize, VectorType.Double);

                    for (int i = 0; i < curve.Count; i++)
                    {
                        double x = curve.X[i];
                        vectorCurve.SetValue(x, curve.Y[i]);
                        Vector result = vectorCurve.Y[vectorCurve.X.IndexOf(x)];
                        SetDerivatives(result, tuple => tuple.PriceFactorType == GetType() && tuple.PriceFactorId == fID.ToCode() && tuple.PropertyName == propertyName && tuple.Coordinates == x.ToString("r", CultureInfo.InvariantCulture), jacobian, inputVectors, adEngine);
                    }
                }
                else
                {
                    vectorCurve = new RateVectorCurve(vectorSize, VectorType.Double, VectorCurveHelpers.AllocatePriceFactorVector);
                    VectorCurveHelpers.FillVectorCurve(vectorCurve, curve, GetKey(), propertyName, tagVectors);
                }
            }

            return vectorCurve;
        }

        private static bool TryGetJacobian(IPriceFactor factor, int vectorSize, out IAlgorithmicDifferentiationEngine adEngine, out string jacobianId, out IJacobian jacobian, out Vector[] inputVectors)
        {
            jacobianId = null;
            jacobian = null;
            inputVectors = null;

            adEngine = VectorEngine.Current as IAlgorithmicDifferentiationEngine;
            if (adEngine == null)
                return false;

            var jacobians = factor.GetParent().Jacobians;
            if (jacobians == null)
                return false;

            Type type = factor.GetType();
            string id = factor.GetID().ToCode();
            foreach (var kvp in jacobians)
            {
                List<PriceID> factors = kvp.Value.GetFactors();
                if (factors.Any(pid => pid.Type == type && pid.Id == id))
                {
                    jacobianId = kvp.Key;
                    jacobian = kvp.Value;
                    break;
                }
            }

            if (jacobianId == null)
                return false;

            // Create a tagged vector for each Jacobian input (row). The value doesn't matter.
            inputVectors = new Vector[jacobian.NumRows];
            for (int j = 0; j < jacobian.NumRows; ++j)
            {
                inputVectors[j] = TaggedVector.TagScalar(vectorSize, 0.0, new Tag(jacobianId + "," + jacobian.RowLabels[j]));
            }

            return true;
        }

        private static void SetDerivatives(Vector result, Func<JacobianColumnId, bool> filter, IJacobian jacobian, Vector[] inputVectors, IAlgorithmicDifferentiationEngine adEngine)
        {
            // Find the Jacobian column for this point
            JacobianColumnId column = jacobian.ColumnLabels.Where(filter).FirstOrDefault();
            if (column == null)
                return;

            int columnIndex;
            jacobian.TryGetColumnIndex(column, out columnIndex);

            // Construct the sensitivities to the input vectors and give them to AD
            using (var cache = Vector.CacheLike(result))
            {
                var dict = new Dictionary<Vector, Vector>(); // input vector => derivative vector
                for (int j = 0; j < jacobian.NumRows; ++j)
                {
                    var delta = jacobian.GetDelta(j, columnIndex);
                    if (delta != 0.0)
                    {
                        dict.Add(inputVectors[j], cache.Get(delta));
                    }
                }

                adEngine.InjectDerivatives(result, dict);
            }
        }

        /// <summary>
        /// Invalidates the vector version of the curve.
        /// </summary>
        /// <param name="sender">The curve that has changed.</param>
        /// <param name="args">An object that holds event data if anything available.</param>
        private void OnCurveModified(object sender, EventArgs args)
        {
            fQuantoFXVolatilityVec = null;
        }
    }

    /// <summary>
    /// Model parameters for <see cref="HullWhite1FactorImpliedInterestRateModel"/>.
    /// </summary>
    [Serializable]
    [DisplayName("Hull White 1 Factor Model Parameters")]
    public class HullWhite1FactorModelParameters : HullWhiteModelParametersBase<HullWhite1FactorImpliedInterestRateModel>
    {
        private readonly RateCurve fSigma;
        private double fAlpha;
        private double fQuantoFXCorrelation;
        private VectorCurveGeneral fZeta;
        private RateCurve fCachedSigma;

        [NonSerialized]
        private RateVectorCurve fSigmaVec;

        [NonSerialized]
        private Vector fAlphaVec;

        [NonSerialized]
        private Vector fQuantoFXCorrelationVec;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        public HullWhite1FactorModelParameters()
        {
            fSigma = new RateCurve();
            fSigma[0.0] = 0.0;

            // Set the sigma curve to use flat-left interpolation and flat extrapolation by default.
            fSigma.SetGetValueMethod(typeof(FlatLeftInterFlatExtrapCurveGetValue).Name);

            fSigma.CurveChanged += OnCurveModified;
        }

        /// <summary>
        /// Mean Reversion Speed.
        /// </summary>
        public double Alpha
        {
            get
            {
                return fAlpha;
            }
            set
            {
                fAlpha = Math.Abs(value) >= CalcUtils.MinReversionRate ? value : 0.0;
                fAlphaVec = null;
            }
        }

        /// <summary>
        /// Volatility curve.
        /// </summary>
        public RateCurve Sigma
        {
            get
            {
                return fSigma;
            }
            set
            {
                fSigma.Assign(value);
            }
        }

        /// <summary>
        /// Quanto FX Correlation.
        /// </summary>
        public double Quanto_FX_Correlation
        {
            get
            {
                return fQuantoFXCorrelation;
            }
            set
            {
                if (value < -1.0 || 1.0 < value)
                    throw new ArgumentException(string.Format("Quanto_FX_Correlation must lie in [-1, 1] for {0}", GetKey()), "value");

                fQuantoFXCorrelation = value;
                fQuantoFXCorrelationVec = null;
            }
        }

        /// <summary>
        /// What model is compatible.
        /// </summary>
        public override Type ModelType()
        {
            return typeof(HullWhite1FactorModelParametersModelBase);
        }

        /// <summary>
        /// Returns the sigma curves for the  HullWhite1FactorModelParameters.
        /// </summary>
        public override IEnumerable<RateCurve> GetSigmas()
        {
            return new[] { Sigma };
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor target)
        {
            base.CopyTo(target);
            var obj = (HullWhite1FactorModelParameters)target;

            obj.Alpha = Alpha;
            obj.Sigma = Sigma;
            obj.Quanto_FX_Correlation = Quanto_FX_Correlation;
        }

        /// <inheritdoc />
        public override void SetGetValueMethod(string getValueMethod, ErrorList errors)
        {
            fSigma.SetGetValueMethod(getValueMethod);
        }

        /// <summary>
        /// Get the factor's vector alpha value, no intervention by the factor model.
        /// </summary>
        public Vector GetAlpha()
        {
            fAlphaVec = VectorFromScalar(fAlpha, fAlphaVec, "Alpha");
            return fAlphaVec;
        }

        /// <summary>
        /// Get the factor's vector sigma curve, no intervention by the factor model.
        /// </summary>
        public RateVectorCurve GetSigma()
        {
            fSigmaVec = VectorCurveFromCurve(fSigma, fSigmaVec, "Sigma");
            return fSigmaVec;
        }

        /// <summary>
        /// Get the factor's vector quanto fx correlation value, no intervention by the factor model.
        /// </summary>
        public Vector GetQuantoFXCorrelation()
        {
            fQuantoFXCorrelationVec = VectorFromScalar(fQuantoFXCorrelation, fQuantoFXCorrelationVec, "Quanto_FX_Correlation");
            return fQuantoFXCorrelationVec;
        }

        /// <summary>
        /// Set the factor's vector alpha value, no intervention by the factor model.
        /// </summary>
        public void SetAlpha(Vector value)
        {
            fAlpha = value[0]; // AllElementsTheSame fails with ADDVectors, so just assume it is true
            GetAlpha().Assign(value);
        }

        /// <summary>
        /// Get value alpha at time t.
        /// </summary>
        public void GetAlpha(Vector alpha, double t)
        {
            var model = fPriceModel as HullWhite1FactorModelParametersModelBase;
            if (model != null)
            {
                model.GetAlpha(alpha, t + fPriceModel.fParent.fTimeShift);
            }
            else
            {
                alpha.Assign(GetAlpha());
            }
        }

        /// <summary>
        /// Get value B at time t for maturity time u. Currently returns just uses 
        /// constant alpha, but will need a switch if we introduce any models for this
        /// class.
        /// </summary>
        public void GetB(Vector vout, double t, double u)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                Vector b = cache.Get();
                Vector alpha = cache.Get();
                GetAlpha(alpha, t); // defers to fModel if available
                b.Assign((1.0 - VectorMath.Exp(-alpha * (u - t))) / alpha);
                vout.AssignConditional(alpha, b, u - t);
            }
        }

        /// <inheritdoc />
        public override string[] GetPointIDs()
        {
            var labels = new GenericArray<string>();
            labels.AddRange(new[] { "Alpha", "Quanto_FX_Correlation" });
            labels.AddRange(DeterministicModelUtils.GetPrefixedPointIDs(Sigma, "Sigma,"));
            labels.AddRange(DeterministicModelUtils.GetPrefixedPointIDs(Quanto_FX_Volatility, "Quanto_FX_Volatility,"));
            return labels.ToArray();
        }

        /// <inheritdoc />
        public override double[] GetPointValues()
        {
            // Consistent order with GetPointIDs().
            var values = new List<double>
            {
                Alpha, Quanto_FX_Correlation
            };
            values.AddRange(Sigma.Y.Select(y => y));
            values.AddRange(Quanto_FX_Volatility.Y.Select(y => y));
            return values.ToArray();
        }

        /// <summary>
        /// Get value of sigma at time t for maturity time u.
        /// </summary>
        public void GetSigma(Vector sigma, double t, double u)
        {
            var model = fPriceModel as HullWhite1FactorModelParametersModelBase;
            if (model != null)
            {
                model.GetSigma(sigma, t + fPriceModel.fParent.fTimeShift, u + fPriceModel.fParent.fTimeShift);
            }
            else
            {
                sigma.Assign(GetSigma()[u - t]);
            }
        }

        /// <summary>
        /// Get value Zeta at time t for maturity time u.
        /// </summary>
        public void GetZeta(Vector vout, double t, double u)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                if (Sigma.Count == 1)
                {
                    Vector alpha = cache.Get();
                    Vector b2t = cache.Get();
                    Vector sigma = cache.Get();

                    GetAlpha(alpha, t); // defers to fModel

                    GetB(b2t, t, 2.0 * (u - t) + t);
                    GetSigma(sigma, t, u);
                    vout.Assign(0.5 * sigma * sigma * VectorMath.Exp(2.0 * alpha * (u - t)) * b2t);
                }
                else
                {
                    VectorCurveGeneral zeta;

                    if (fPriceModel != null)
                    {
                        // Always recalculate zeta when a model is attached.
                        zeta = new VectorCurveGeneral(fParent.NumScenarios, VectorType.Double, VectorAllocation.AllocateFromCache(cache));
                        CalculateZeta(zeta);
                    }
                    else
                    {
                        zeta = fZeta;
                        RefreshZeta();
                    }

                    vout.Assign(zeta[u - t]);
                }
            }
        }

        /// <inheritdoc />
        public override void Prepare()
        {
            base.Prepare();

            if (Sigma.Count <= 1)
                return;

            // Perform integration to get the time 0 zeta curve. 
            fZeta = new VectorCurveGeneral(fParent.NumScenarios, VectorType.Double);
            CalculateZeta(fZeta);

            // Remember the sigma curve we've just integrated.
            fCachedSigma = new RateCurve();
            fCachedSigma.Assign(fSigma);
        }

        /// <inheritdoc />
        public override Vector[] PointValues(Func<Vector> alloc, double t)
        {
            var values = new GenericArray<Vector>();
            Vector alpha = alloc();
            GetAlpha(alpha, t);
            values.Add(alpha);

            values.AddRange(DeterministicModelUtils.ConvertScalarCollectionToVectorArray(alloc, Quanto_FX_Correlation));

            for (int pointIndex = 0; pointIndex < Sigma.Count; ++pointIndex)
            {
                Vector sigma = alloc();
                GetSigma(sigma, t, t + Sigma.X[pointIndex]);
                values.Add(sigma);
            }

            values.AddRange(DeterministicModelUtils.ConvertCurveToVectorArray(alloc, Quanto_FX_Volatility));
            return values.ToArray();
        }

        /// <summary>
        /// Set volatility parameter.
        /// </summary>
        /// <remarks>Implementation of IHullWhiteParameters.</remarks>
        public void SetConstantSigma(double value)
        {
            Debug.Assert(value >= 0.0, "Sigma cannot be negative");

            fSigma.Clear();
            fSigma.X.Add(0.0);
            fSigma.Y.Add(value);
        }

        /// <inheritdoc />
        public override void SetQuantoProperties(RateCurve value, CurveType curveType, CorrelationHelper correlationHelper)
        {
            base.SetQuantoProperties(value, curveType, correlationHelper);

            // In the 1 factor class assign just a single correlation
            Quanto_FX_Correlation = correlationHelper.Value;
        }

        /// <inheritdoc />
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            string modelKey = GetKey();
            HullWhiteParameterValidation.ValidateVolatility(Sigma, "Sigma", errors, modelKey);
            Alpha = HullWhiteParameterValidation.GetValidMeanReversion(Alpha, "Alpha", errors, modelKey);
        }

        /// <summary>
        /// Calculate zeta.
        /// </summary>
        private void CalculateZeta(VectorCurveGeneral zeta)
        {
            const double MaxTimeBetweenPoints = CalcUtils.DAYS_IN_MONTH / CalcUtils.DAY_IN_YEARS;

            using (var cache = Vector.Cache(GetVectorSize()))
            {
                Vector integral = cache.Get();
                Vector cumulativeIntegral = cache.GetClear();
                zeta.AppendZeroVector(0.0);

                double a = 0.0;

                for (int i = 0; i < Sigma.Count; i++)
                {
                    if (Sigma.X[i] <= 0.0)
                        continue;

                    double b = Sigma.X[i];

                    if (b - a > MaxTimeBetweenPoints)
                    {
                        b = a + MaxTimeBetweenPoints;

                        // Make sure we consider this sigma point next time.
                        i--;
                    }

                    integral.Clear();
                    IntegrationUtils<HullWhite1FactorModelParameters>.SimpsonAdaptiveQuadrature(ZetaIntegrand, this, integral, a, b, CalcUtils.TINY, 10);
                    cumulativeIntegral.Add(integral);
                    zeta.AppendVector(b, cumulativeIntegral);

                    a = b;
                }
            }
        }

        /// <summary>
        /// Recomputes Zeta when necessary.
        /// </summary>
        private void RefreshZeta()
        {
            bool needsRecalculation = false;

            int numberOfSigmaPoints = fSigma.Count;

            if (numberOfSigmaPoints > 1)
            {
                if (fZeta == null || numberOfSigmaPoints != fCachedSigma.Count)
                {
                    needsRecalculation = true;
                }
                else
                {
                    for (int i = 0; i < numberOfSigmaPoints; i++)
                    {
                        if (fSigma.X[i] != fCachedSigma.X[i] || fSigma.Y[i] != fCachedSigma.Y[i])
                        {
                            needsRecalculation = true;
                            break;
                        }
                    }
                }
            }

            // Recompute Zeta if necessary.
            if (needsRecalculation)
                Prepare();
        }

        private void ZetaIntegrand(double s, HullWhite1FactorModelParameters modelParameters, Vector vout)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                Vector alpha = cache.Get();
                Vector sigma = cache.Get();

                modelParameters.GetSigma(sigma, 0.0, s);
                modelParameters.GetAlpha(alpha, 0.0);

                vout.Assign(VectorMath.Exp(2.0 * alpha * s) * sigma * sigma);
            }
        }

        /// <summary>
        /// Invalidates the vector version of the curve.
        /// </summary>
        /// <param name="sender">The curve that has changed.</param>
        /// <param name="args">An object that holds event data if anything available.</param>
        private void OnCurveModified(object sender, EventArgs args)
        {
            fSigmaVec = null;
        }
    }

    /// <summary>
    /// Model parameters for <see cref="HullWhite2FactorInterestRateModel"/>.
    /// </summary>
    [Serializable,
    DisplayName("Hull White 2 Factor Model Parameters")]
    public class HullWhite2FactorModelParameters : HullWhiteModelParametersBase<HullWhite2FactorImpliedInterestRateModel>
    {
        private double fAlpha1;
        private double fAlpha2;
        private double fCorrelation;
        private double fQuantoFXCorrelation1;
        private double fQuantoFXCorrelation2;
        private RateCurve fSigma1;
        private RateCurve fSigma2;

        [NonSerialized]
        private Vector fAlpha1Vec;

        [NonSerialized]
        private Vector fAlpha2Vec;

        [NonSerialized]
        private RateVectorCurve fSigma1Vec;

        [NonSerialized]
        private RateVectorCurve fSigma2Vec;

        [NonSerialized]
        private Vector fQuantoFXCorrelation1Vec;

        [NonSerialized]
        private Vector fQuantoFXCorrelation2Vec;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        public HullWhite2FactorModelParameters()
        {
            fSigma1 = new RateCurve();
            fSigma2 = new RateCurve();
            fSigma1[0.0] = 0.0;
            fSigma2[0.0] = 0.0;
            fSigma1.CurveChanged += OnCurve1Modified;
            fSigma2.CurveChanged += OnCurve2Modified;
        }

        /// <summary>
        /// Mean Reversion Speed for factor 1.
        /// </summary>
        public double Alpha_1
        {
            get
            {
                return fAlpha1;
            }
            set
            {
                fAlpha1 = value >= CalcUtils.MinReversionRate ? value : 0.0;
                fAlpha1Vec = null;
            }
        }

        /// <summary>
        /// Volatility curve for factor 1.
        /// </summary>
        public RateCurve Sigma_1
        {
            get
            {
                return fSigma1;
            }
            set
            {
                fSigma1.Assign(value);
            }
        }

        /// <summary>
        /// Quanto FX Correlation with first factor.
        /// </summary>
        public double Quanto_FX_Correlation_1
        {
            get
            {
                return fQuantoFXCorrelation1;
            }
            set
            {
                if (value < -1.0 || 1.0 < value)
                    throw new ArgumentException(string.Format("Quanto_FX_Correlation_1 must lie in [-1, 1] for {0}", GetKey()), "value");

                fQuantoFXCorrelation1 = value;
                fQuantoFXCorrelation1Vec = null;
            }
        }

        /// <summary>
        /// Mean Reversion Speed for factor 2.
        /// </summary>
        public double Alpha_2
        {
            get
            {
                return fAlpha2;
            }
            set
            {
                fAlpha2 = value >= CalcUtils.MinReversionRate ? value : 0.0;
                fAlpha2Vec = null;
            }
        }

        /// <summary>
        /// Volatility curve for factor 2.
        /// </summary>
        public RateCurve Sigma_2
        {
            get
            {
                return fSigma2;
            }
            set
            {
                fSigma2.Assign(value);
            }
        }

        /// <summary>
        /// Quanto FX Correlation with first factor.
        /// </summary>
        public double Quanto_FX_Correlation_2
        {
            get
            {
                return fQuantoFXCorrelation2;
            }
            set
            {
                if (value < -1.0 || 1.0 < value)
                    throw new ArgumentException(string.Format("Quanto_FX_Correlation_2 must lie in [-1, 1] for {0}", GetKey()), "value");

                fQuantoFXCorrelation2 = value;
                fQuantoFXCorrelation2Vec = null;
            }
        }

        /// <summary>
        /// Correlation between factor 1 and factor 2.
        /// </summary>
        public double Correlation
        {
            get
            {
                return fCorrelation;
            }
            set
            {
                if (value < -1.0 || 1.0 < value)
                    throw new ArgumentException(string.Format("Correlation must lie in [-1, 1] for {0}", GetKey()), "value");

                fCorrelation = value;
            }
        }

        /// <summary>
        /// Returns the sigma curves for the HullWhite2FactorModelParameters.
        /// </summary>
        public override IEnumerable<RateCurve> GetSigmas()
        {
            return new[] { Sigma_1, Sigma_2 };
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);
            var obj = (HullWhite2FactorModelParameters)to;

            obj.Alpha_1                 = this.Alpha_1;
            obj.Sigma_1                 = this.Sigma_1;
            obj.Alpha_2                 = this.Alpha_2;
            obj.Sigma_2                 = this.Sigma_2;
            obj.Correlation             = this.Correlation;
            obj.Quanto_FX_Correlation_1 = this.Quanto_FX_Correlation_1;
            obj.Quanto_FX_Correlation_2 = this.Quanto_FX_Correlation_2;
        }
        
        /// <inheritdoc />
        public override string[] GetPointIDs()
        {
            var labels = new GenericArray<string>();
            labels.AddRange(new[] { "Alpha_1", "Alpha_2", "Quanto_FX_Correlation_1", "Quanto_FX_Correlation_2", "Correlation" });
            labels.AddRange(DeterministicModelUtils.GetPrefixedPointIDs(Sigma_1, "Sigma_1,"));
            labels.AddRange(DeterministicModelUtils.GetPrefixedPointIDs(Sigma_2, "Sigma_2,"));
            labels.AddRange(DeterministicModelUtils.GetPrefixedPointIDs(Quanto_FX_Volatility, "Quanto_FX_Volatility,"));
            return labels.ToArray();
        }

        /// <inheritdoc />
        public override void SetGetValueMethod(string getValueMethod, ErrorList errors)
        {
            fSigma1.SetGetValueMethod(getValueMethod);
            fSigma2.SetGetValueMethod(getValueMethod);
        }

        /// <inheritdoc />
        public override Vector[] PointValues(Func<Vector> alloc, double t)
        {
            var values = new GenericArray<Vector>();
            values.AddRange(DeterministicModelUtils.ConvertScalarCollectionToVectorArray(alloc, Alpha_1, Alpha_2, Quanto_FX_Correlation_1, Quanto_FX_Correlation_2, Correlation));
            values.AddRange(DeterministicModelUtils.ConvertCurveToVectorArray(alloc, Sigma_1));
            values.AddRange(DeterministicModelUtils.ConvertCurveToVectorArray(alloc, Sigma_2));
            values.AddRange(DeterministicModelUtils.ConvertCurveToVectorArray(alloc, Quanto_FX_Volatility));
            return values.ToArray();
        }

        /// <inheritdoc />
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            string modelKey = GetKey();
            HullWhiteParameterValidation.ValidateVolatility(Sigma_1, "Sigma_1", errors, modelKey);
            Alpha_1 = HullWhiteParameterValidation.GetValidMeanReversion(Alpha_1, "Alpha_1", errors, modelKey);
            HullWhiteParameterValidation.ValidateVolatility(Sigma_2, "Sigma_2", errors, modelKey);
            Alpha_2 = HullWhiteParameterValidation.GetValidMeanReversion(Alpha_2, "Alpha_2", errors, modelKey);

            if (Correlation < -1.0 || Correlation > 1.0)
                errors.Add(ErrorLevel.Error, string.Format("Correlation must lie in [-1, 1] for {0}.", modelKey));
        }

        /// <inheritdoc />
        public override void SetQuantoProperties(RateCurve value, CurveType curveType, CorrelationHelper correlationHelper)
        {
            base.SetQuantoProperties(value, curveType, correlationHelper);

            // In the 2 factor case we choose the quanto correlations to maximise the determinant of the correlation matrix.
            double rho12 = Correlation;
            double eta1 = Sigma_1[0.0];
            double eta2 = Sigma_2[0.0];
            double correl = correlationHelper.Value;

            double correlOverSqrRoot = correl / Math.Sqrt(eta1 * eta1 + eta2 * eta2 + 2.0 * eta1 * eta2 * rho12);

            Quanto_FX_Correlation_1 = (eta1 + eta2 * rho12) * correlOverSqrRoot;
            Quanto_FX_Correlation_2 = (eta1 * rho12 + eta2) * correlOverSqrRoot;
        }

        /// <summary>
        /// Get the factor's vector alpha value, no intervention by the factor model.
        /// </summary>
        public Vector GetAlpha(int i)
        {
            switch (i)
            {
                case 0:
                    fAlpha1Vec = VectorFromScalar(fAlpha1, fAlpha1Vec, "Alpha_1");
                    return fAlpha1Vec;

                case 1:
                    fAlpha2Vec = VectorFromScalar(fAlpha2, fAlpha2Vec, "Alpha_2");
                    return fAlpha2Vec;

                default:
                    throw new ArgumentOutOfRangeException("i should be 0 or 1", "i");
            }
        }

        /// <summary>
        /// Get the factor's vector sigma curve, no intervention by the factor model.
        /// </summary>
        public RateVectorCurve GetSigma(int i)
        {
            switch (i)
            {
                case 0:
                    fSigma1Vec = VectorCurveFromCurve(fSigma1, fSigma1Vec, "Sigma_1");
                    return fSigma1Vec;

                case 1:
                    fSigma2Vec = VectorCurveFromCurve(fSigma2, fSigma2Vec, "Sigma_2");
                    return fSigma2Vec;

                default:
                    throw new ArgumentOutOfRangeException("i should be 0 or 1", "i");
            }
        }

        /// <summary>
        /// Get the factor's vector quanto fx correlation value, no intervention by the factor model.
        /// </summary>
        public Vector GetQuantoFXCorrelation(int i)
        {
            switch (i)
            {
                case 0:
                    fQuantoFXCorrelation1Vec = VectorFromScalar(fQuantoFXCorrelation1, fQuantoFXCorrelation1Vec, "Quanto_FX_Correlation_1");
                    return fQuantoFXCorrelation1Vec;

                case 1:
                    fQuantoFXCorrelation2Vec = VectorFromScalar(fQuantoFXCorrelation2, fQuantoFXCorrelation2Vec, "Quanto_FX_Correlation_2");
                    return fQuantoFXCorrelation2Vec;

                default:
                    throw new ArgumentOutOfRangeException("i should be 0 or 1", "i");
            }
        }

        /// <summary>
        /// Invalidates the vector version of the curve.
        /// </summary>
        private void OnCurve1Modified(object sender, EventArgs args)
        {
            fSigma1Vec = null;
        }

        /// <summary>
        /// Invalidates the vector version of the curve.
        /// </summary>
        private void OnCurve2Modified(object sender, EventArgs args)
        {
            fSigma2Vec = null;
        }
    }
}
