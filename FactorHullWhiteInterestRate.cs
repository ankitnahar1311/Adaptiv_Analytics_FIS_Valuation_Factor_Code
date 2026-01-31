// <summary>
// Risk Factors and Price models for 1 and 2 factor Gaussian HJM.
// </summary>

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Static class representing needed constant for factor Ids.
    /// </summary>
    public static class ConstFactorIds
    {
        public const string FactorIdPrefix = "F";
        public const string F1 = FactorIdPrefix + "1";
        public const string F2 = FactorIdPrefix + "2";
    }

    /// <summary>
    /// A state variable for Hull-White IR Models.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Hull-White Interest Rate Process")]
    public class HWInterestRateProcess : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Base class for Gaussian HJM model for Interest Rate.
    /// </summary>
    [Serializable]
    public abstract class GaussianHJMModel : InterestRateModel
    {
        public const string ModelName = "HWInterestRate";

        // Quanto cached variable
        [NonSerialized]
        protected bool fIsQuantoCorrection = false;
        [NonSerialized]
        protected List<RateVectorCurve> fIntegralK = null;

        // Stochastic processes and simulation
        [NonSerialized]
        protected List<CorrelatedNormal> fNormalDraws = null;
        [NonSerialized]
        protected List<HWInterestRateProcess> fStochasticProcesses = null;

        // Cached Variables
        [NonSerialized]
        protected List<RateVectorCurve> fProcessVariance = null;
        [NonSerialized]
        protected List<RateVectorCurve> fIntegralI = null;
        [NonSerialized]
        protected List<RateVectorCurve> fIntegralH = null;

        // Last value of the FXVol curve stored to fix integral extrapolation
        [NonSerialized]
        protected Vector fLastFXVol = null;

        /// <summary>
        /// The number of underlying drivers.
        /// </summary>
        /// <remarks>
        /// We would like to get this directly from the model parameters price factor, but there are many instances where <see cref="PriceModel.AttachProcesses"/> is called before <see cref="PriceModel.RegisterDependent"/>.
        /// </remarks>
        protected abstract int Dimension
        {
            get;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fNormalDraws = new List<CorrelatedNormal>();
            fStochasticProcesses = new List<HWInterestRateProcess>();
            for (int i = 1; i <= Dimension; ++i)
            {
                string id = ModelName + FactorID.CodeSeparator + fID + FactorID.CodeSeparator + "F" + i.ToString();
                fNormalDraws.Add(riskFactors.RegisterCorrelatedNormal(id));
                fStochasticProcesses.Add(riskFactors.RegisterFactor<HWInterestRateProcess>(id));
            }
        }

        /// <summary>
        /// Use the default deflator.
        /// </summary>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            // Use the first component to determine the time grid (both component have the same time grid)
            TimeGridDeflation(vout, t, u, fStochasticProcesses[0].Path().X);
        }

        /// <summary>
        /// Discount factor at time t for maturity time u.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0.0)
            {
                vout.Assign(VectorMath.Exp(-fPriceFactor.GetVectorCurve()[u] * u));
            }
            else if (t == u)
            {
                vout.Assign(1.0);
            }
            else
            {
                using (var cache = Vector.CacheLike(vout))
                {
                    var curve = fPriceFactor.GetVectorCurve();
                    var exponent = cache.Get(curve[u] * u - curve[t] * t);
                    PerfomHWCalc(vout, exponent, t, u);
                }
            }
        }

        /// <inheritdoc />
        /// <remarks>
        /// The Value Map does not call GeneratePaths, but requires the integrals to be built.
        /// </remarks>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            // Cache deterministic integral and if need the quanto correction
            ComputeDeterministicIntegrals();
            ComputeQuantoCorrection(factors.BaseCcyCode);
        }

        /// <inheritdoc />
        /// <remarks>
        /// GeneratePaths() is also called in cases where Prepare() is not, so the integrals are also built here.
        /// </remarks>
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);

            // Cache deterministic integral and if need the quanto correction
            PriceFactorList priceFactors = generator.PriceFactors;
            ComputeDeterministicIntegrals();
            ComputeQuantoCorrection(priceFactors.BaseCcyCode);

            if (priceFactors.NumScenarios < 1)
                return;

            TimeGridIterator scenarioGrid = generator.TimeIterator();
            VectorCurve[] paths = new VectorCurve[fStochasticProcesses.Count];
            for (int i = 0; i < fStochasticProcesses.Count; ++i)
                paths[i] = generator.InitialiseRiskFactorPath(fStochasticProcesses[i]);

            Evolve(generator);
        }

        /// <summary>
        /// Validate model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            HullWhiteParameterValidation.ValidateQuantoFXVolatility(GetQuantoFXVolatility(), errors, GetKey());
        }

        /// <summary>
        /// Returns a vector allocator suitable for storing long-lived state derived from price factor state.
        /// </summary>
        protected static VectorAllocation.AllocateFunc GetVectorAllocator()
        {
            if (VectorEngine.Current is IAlgorithmicDifferentiationEngine)
                return VectorAllocation.AllocateDefault();

            return (type, size) => ScalarVector.Create(size, 0.0);
        }

        /// <summary>
        /// Return the number of stochastic factors.
        /// </summary>
        protected abstract int GetDimension();

        /// <summary>
        /// The Quanto FX Volatility.
        /// </summary>
        protected abstract VolCurve GetQuantoFXVolatility();

        /// <summary>
        /// Returns the vector version of the Quanto FX Volatility.
        /// </summary>
        protected abstract RateVectorCurve GetQuantoFXVolatilityVec();

        /// <summary>
        /// Get market price of risk parameter for factor i.
        /// </summary>
        protected abstract double GetLambda(int i);

        /// <summary>
        /// Get mean reversion speed parameter for factor i.
        /// </summary>
        protected abstract void GetAlpha(Vector vout, int i);

        /// <summary>
        /// Get Sigma curve parameter for factor i.
        /// </summary>
        protected abstract RateVectorCurve GetSigmaCurve(int i);

        /// <summary>
        /// Returns true if the volatility curve contains only one point.
        /// </summary>
        protected abstract bool IsConstantSigma(int i);

        /// <summary>
        /// Get Quanto FX Correlation parameter for factor i.
        /// </summary>
        protected abstract double GetQuantoFXCorrelation(int i);

        /// <summary>
        /// Get the vector version of the Quanto FX Correlation parameter for factor i.
        /// </summary>
        protected abstract Vector GetQuantoFXCorrelationVec(int i);

        /// <summary>
        /// Compute the deterministic and stochastic components of the discount factor at time t for maturity u.
        /// </summary>
        protected void DiscountFactorExponent(int i, Vector stochasticExponent, Vector stochasticScaling, Vector driftExponent, double t, double u)
        {
            using (var cache = Vector.Cache(fParent.NumScenarios))
            {
                Vector alpha = cache.Get();
                GetAlpha(alpha, i);
                double lambda = GetLambda(i);
                Vector quantoAdj = cache.Get(0.0);
                if (fIsQuantoCorrection)
                {
                    Vector integralK = cache.Get();
                    GetIntegralK(integralK, i, t);
                    quantoAdj.Assign(GetQuantoFXCorrelationVec(i) * integralK);
                }

                Vector variance = cache.Get();
                GetProcessVariance(variance, i, t);

                Vector alphaZero = CalcUtils.IsTinyReversionRate(cache, alpha);

                driftExponent.Clear();

                if (alphaZero.MaxElement() > 0)
                {
                    // This computes: stochasticScaling := B(u-t) = (u-t)
                    stochasticScaling.Assign(u - t);

                    // This computes: driftExponent =: B(u-t){ [-U(t) +(t+u)*J(t)]/2 +lambda* H(t)-quantoAdj}
                    Vector integralU = cache.Get();
                    GetIntegralU(integralU, i, t);
                    driftExponent.AssignConditional(alphaZero, 0.5 * (u + t) * variance - integralU - quantoAdj, driftExponent);
                }

                if (alphaZero.MinElement() <= 0)
                {
                    Vector expAlphaumt = cache.Get(VectorMath.Exp(-alpha * (u - t)));

                    // This computes: B(u - t) 
                    stochasticScaling.Assign((1 - expAlphaumt) / alpha);

                    // This computes: driftExponent := B(u-t){ [I(t) - [1+exp(-alpha*(u-t))]*J(t)/2]/alpha +lambda* H(t)-quantoAdj}
                    Vector integralI = cache.Get();
                    GetIntegralI(integralI, i, t);
                    driftExponent.AssignConditional(alphaZero, driftExponent, (integralI - 0.5 * (1 + expAlphaumt) * variance) / alpha - quantoAdj);
                }

                if (!CalcUtils.IsTiny(lambda))
                {
                    Vector integralH = cache.Get();
                    GetIntegralH(integralH, i, t);
                    driftExponent.Add(lambda * integralH);
                }

                driftExponent.MultiplyBy(stochasticScaling);

                fStochasticProcesses[i].Path().GetValue(stochasticExponent, t);
            }
        }

        /// <summary>
        /// Perform the actual HW calculation
        /// </summary>
        /// <param name="vout">The return value</param>
        /// <param name="exponent">The scalar value</param>
        /// <param name="t">The stochastic time</param>
        /// <param name="u">The forward time</param>
        protected virtual void PerfomHWCalc(Vector vout, Vector exponent, double t, double u)
        {
            // A general implementation, specialised below to be more efficient for the one factor variant
            using (var cache = Vector.CacheLike(vout))
            {
                Vector stochastic = cache.Get();
                Vector stochasticSum = cache.GetClear();
                Vector negExponent = cache.Get(exponent);
                Vector stochasticScaling = cache.Get();
                Vector scalarExponentAdjustment = cache.Get();
                for (int i = 0; i < GetDimension(); ++i)
                {
                    DiscountFactorExponent(i, stochastic, stochasticScaling, scalarExponentAdjustment, t, u);

                    negExponent.Add(scalarExponentAdjustment);
                    stochasticSum.Add(stochasticScaling * stochastic);
                }

                Vector crossTerm = cache.Get();
                DiscountFactorExponentCrossTerm(crossTerm, t, u);
                negExponent.Add(crossTerm);
                negExponent.MultiplyBy(-1.0);
                Vector one = cache.Get(1.0);
                VectorEngine.Current.Maths.HullWhite(vout, stochasticSum, one, negExponent);
            }
        }

        /// <summary>
        /// Compute cross term of deterministic and stochastic components of the discount factor at time t for maturity u.
        /// </summary>
        protected virtual void DiscountFactorExponentCrossTerm(Vector driftExponent, double t, double u)
        {
            driftExponent.Assign(0.0);
        }

        /// <summary>
        /// Get the correction factor for the integrals which differs between the 1 factor model and the 2 factor model.
        /// </summary>
        /// <param name="t1">The starting time.</param>
        /// <param name="t2">The ending time.</param>
        /// <param name="alpha">The mean reversion parameter of the HW model.</param>
        protected CorrectionFactorParameters GetCorrectionFactor(Func<Vector> allocate, double t1, double t2, Vector alpha)
        {
            Vector v = allocate();
            v.Assign(VectorMath.Exp(alpha * -(t2 - t1)));
            return new CorrectionFactorParameters(v, t2);
        }

        /// <summary>
        /// Initialise and calculate cached integrals fProcessVariance, fIntegralA 
        /// and fIntegralU used by the model as a function t (time of simulation).
        /// Numerical integration is skipped when volatility is constant.
        /// </summary>
        protected virtual void ComputeDeterministicIntegrals()
        {
            fProcessVariance = new List<RateVectorCurve>();
            fIntegralI = new List<RateVectorCurve>();
            fIntegralH = new List<RateVectorCurve>();

            VectorAllocation.AllocateFunc vectorAllocator = GetVectorAllocator();

            for (int i = 0; i < GetDimension(); ++i)
            {
                if (IsConstantSigma(i))
                {
                    // Constant sigma case will be computed on demand
                    fProcessVariance.Add(null);
                    fIntegralI.Add(null);
                    fIntegralH.Add(null);
                    continue;
                }

                using (var cache = Vector.Cache(fParent.NumScenarios))
                {
                    Vector alpha = cache.Get();
                    GetAlpha(alpha, i);
                    Vector alphaZero = CalcUtils.IsTinyReversionRate(cache, alpha);
                    var modifiedSigma = new RateVectorCurve(fParent.NumScenarios, VectorType.Double, (type, size) => cache.Get());

                    fProcessVariance.Add(new RateVectorCurve(fParent.NumScenarios, VectorType.Double, vectorAllocator));
                    fIntegralI.Add(new RateVectorCurve(fParent.NumScenarios, VectorType.Double, vectorAllocator));
                    fIntegralH.Add(new RateVectorCurve(fParent.NumScenarios, VectorType.Double, vectorAllocator));

                    // Create a modified sigma curve containing more (or as many) points. The distance between two points 
                    // is no more than 30 / 365 i.e. a month in our time grid. This is required to get relatively close 
                    // points when calculating the integrals and then interpolating the curve in GetValue().
                    // NOTE: MONTH_IN_YEARS is not used here to maximize the probability of not having to interpolate 
                    // the integrals calculated based on that curve, when GetValue() is called.
                    AddMorePointsToCurve(modifiedSigma, GetSigmaCurve(i),
                                              CalcUtils.DAY_IN_YEARS * CalcUtils.DAYS_IN_MONTH);

                    Debug.Assert(modifiedSigma.X[0] == 0.0,
                                 "The first point in the modified sigma curve must be at time 0.0.");

                    Vector resIntegral = cache.Get();
                    var parameters = new IntegrandParameters
                    {
                        fAlpha1 = cache.Get(fParent.NumScenarios),
                        fAlpha2 = cache.Get(fParent.NumScenarios),
                        fT = 0.0,
                        fCurve1 = modifiedSigma,
                        fCurve2 = modifiedSigma,
                    };

                    parameters.fAlpha1.Assign(alpha);
                    parameters.fAlpha2.Assign(alpha);

                    // Points in 0.0 required for interpolation.
                    fProcessVariance[i].AppendVector(0.0, 0.0);
                    fIntegralI[i].AppendVector(0.0, 0.0);
                    fIntegralH[i].AppendVector(0.0, 0.0);

                    Vector toAppend = cache.GetClear();
                    VectorEngine.For(1, modifiedSigma.Count, j =>
                    {
                        double t = modifiedSigma.X[j];

                        CorrectionFactorParameters correctionFactor = GetCorrectionFactor(cache.Get, modifiedSigma.X[j - 1], t, alpha);
                        parameters.fT = correctionFactor.T;

                        IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandH, parameters, resIntegral,
                                                                 modifiedSigma.X[j - 1], modifiedSigma.X[j],
                                                                 CalcUtils.SMALL, 5);
                        fIntegralH[i].AppendVector(t, resIntegral + correctionFactor.CorrectionFactor * fIntegralH[i].LastY());

                        if (alphaZero.MaxElement() > 0)
                        {
                            IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandU, parameters, resIntegral,
                                                                     modifiedSigma.X[j - 1], modifiedSigma.X[j],
                                                                     CalcUtils.SMALL, 5);
                            toAppend.AssignConditional(alphaZero, resIntegral + fIntegralI[i].LastY(), toAppend);
                        }

                        if (alphaZero.MinElement() <= 0)
                        {
                            IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandI1, parameters, resIntegral,
                                                           modifiedSigma.X[j - 1], modifiedSigma.X[j],
                                                           CalcUtils.SMALL, 5);
                            toAppend.AssignConditional(alphaZero, toAppend, resIntegral + correctionFactor.CorrectionFactor * fIntegralI[i].LastY());
                        }

                        fIntegralI[i].AppendVector(t, toAppend);

                        IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandJ, parameters, resIntegral,
                                                                 modifiedSigma.X[j - 1], modifiedSigma.X[j],
                                                                 CalcUtils.SMALL, 5);
                        fProcessVariance[i].AppendVector(t, resIntegral + correctionFactor.CorrectionFactor * correctionFactor.CorrectionFactor * fProcessVariance[i].LastY());

                        return LoopAction.Continue;
                    });
                }
            }
        }

        /// <summary>
        /// Integrand function H.
        /// </summary>
        protected void IntegrandH(double s, IntegrandParameters integrandParameters, Vector vout)
        {
            vout.Assign(integrandParameters.fCurve1[s] * VectorMath.Exp(integrandParameters.fAlpha1 * (s - integrandParameters.fT)));
        }

        /// <summary>
        /// Integrand function I1.
        /// </summary>
        protected void IntegrandI1(double s, IntegrandParameters integrandParameters, Vector vout)
        {
            IntegrandI(vout, integrandParameters.fCurve1[s], integrandParameters.fCurve2[s], integrandParameters.fAlpha1, (s - integrandParameters.fT));
        }

        /// <summary>
        /// Integrand function I2.
        /// </summary>
        protected void IntegrandI2(double s, IntegrandParameters integrandParameters, Vector vout)
        {
            IntegrandI(vout, integrandParameters.fCurve1[s], integrandParameters.fCurve2[s], integrandParameters.fAlpha2, (s - integrandParameters.fT));
        }

        /// <summary>
        /// Integrand function I.
        /// </summary>
        protected void IntegrandI(Vector vout, VectorInter sigma1, VectorInter sigma2, Vector alpha, double s)
        {
            vout.Assign(sigma1 * sigma2 * VectorMath.Exp(alpha * s));
        }

        /// <summary>
        /// Integrand function U.
        /// </summary>
        protected void IntegrandU(double s, IntegrandParameters integrandParameters, Vector vout)
        {
            vout.Assign(integrandParameters.fCurve1[s] * integrandParameters.fCurve2[s] * s);
        }

        /// <summary>
        /// Integrand function J.
        /// </summary>
        protected void IntegrandJ(double s, IntegrandParameters integrandParameters, Vector vout)
        {
            vout.Assign(integrandParameters.fCurve1[s] * integrandParameters.fCurve2[s] * VectorMath.Exp((integrandParameters.fAlpha1 + integrandParameters.fAlpha2) * (s - integrandParameters.fT)));
        }

        /// <summary>
        /// Simulate stochastic processes on the grid times.
        /// </summary>
        protected abstract void Evolve(ScenarioGenerator generator);

        /// <summary>
        /// Accessor for variance of stochastic process at time t for component i.
        /// Retrieve either cached value or compute explicitly the integral.
        /// Handle the extrapolation of the integral.
        /// </summary>
        /// <remarks> Corresponds to Jii in the theory guide.</remarks>
        protected void GetProcessVariance(Vector vout, int i, double t)
        {
            // Term structure sigma case
            if (fProcessVariance[i] != null && t <= fProcessVariance[i].LastX())
            {
                vout.Assign(fProcessVariance[i][t]);
                return;
            }

            // Explicit integration
            // Constant sigma case computed on demand between 0 and t
            // Extrapolation between last time point available and t
            // After last point available, the integration suppose flat extrapolation of the integrands
            using (var cache = Vector.CacheLike(vout))
            {
                Vector sigma = GetSigmaCurve(i).LastY();
                Vector vol = cache.Get(sigma * sigma);
                Vector alpha = cache.Get();
                GetAlpha(alpha, i);
                alpha.MultiplyBy(2.0);
                ExplicitIntegration(vout, t, fProcessVariance[i], vol, alpha);
            }
        }

        /// <summary>
        /// Calculate int_{s=0}^t vol(s) * exp(exponent * (s-t) ) ds.
        /// If integral is null, the vol is constant for s=0 to t.
        /// Otherwise, the extrapolation from last time point to t is added to last value on integral.
        /// </summary>
        protected void ExplicitIntegration(Vector vout, double t, RateVectorCurve integral, Vector vol, Vector exponent)
        {
            double d;
            if (vol.AllElementsTheSame(out d) && d == 0.0)
            {
                if (CurveUtils.IsPopulatedVectorCurve(integral))
                {
                    vout.Assign(integral.LastY());
                }
                else
                {
                    vout.Clear();
                }
            }
            else
            {
                using (var cache = Vector.CacheLike(vout))
                {
                    double begin = 0.0;
                    Vector expBegin = cache.Get(1.0);
                    vout.Clear();

                    if (CurveUtils.IsPopulatedVectorCurve(integral))
                    {
                        begin = integral.LastX();
                        expBegin.Assign(VectorMath.Exp(exponent * begin));
                        vout.Assign(integral.LastY());
                    }

                    Vector exponentZero = CalcUtils.IsTinyReversionRate(cache, exponent);
                    Vector temp = cache.Get();
                    temp.AssignConditional(exponentZero, vol * (t - begin),
                        vol / exponent * (1 - VectorMath.Exp(-exponent * t) * expBegin));
                    vout.Add(temp);
                }
            }
        }

        /// <summary>
        /// Calculate int_{s=0}^t vol(s) * s ) ds.
        /// If integral is null, the vols is constant for s=0 to t.
        /// Otherwise, the extrapolation from last time point to t is added to last value on integral.
        /// </summary>
        protected void ExplicitIntegrationUIntegral(Vector vout, double t, RateVectorCurve integral, Vector vols)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                double begin = 0.0;
                Vector result = cache.Get(0.0);

                if (integral != null)
                {
                    begin = integral.LastX();
                    result.Assign(integral.LastY());
                }

                vout.Assign(result + vols * (t * t - begin * begin) * 0.5);
            }
        }

        /// <summary>
        /// Generate a modified curve with potentially more points constituting it.
        /// </summary>
        /// <remarks> This method takes an initial curve and a time interval as arguments and 
        /// it returns a modified curve passed as an argument. This method is adding extra points
        /// between two points in the initial curve when the distance between to consecutive points
        /// is more than the time interval. The extra points are then added to be equidistant between the two
        /// initial consecutive points. The distance between two consecutive points in the final curve will
        /// therefore always be less or equal than the time interval.
        /// </remarks>
        protected void AddMorePointsToCurve(RateVectorCurve modifiedCurve, RateVectorCurve initialCurve, double timeInterval)
        {
            Debug.Assert(modifiedCurve.Count == 0, "The modified curve must be clear.");

            double previousX = 0.0;

            // 0.0 is the first point in any cases.
            modifiedCurve.AppendVector(0.0, initialCurve[0.0]);

            VectorEngine.For(initialCurve.X[0] != 0.0 ? 0 : 1, initialCurve.Count, j =>
            {
                int kint = (int)Math.Floor((initialCurve.X[j] - previousX) / timeInterval) + 1;
                double k = kint;

                VectorEngine.For(1, kint + 1, i =>
                {
                    var x = previousX + i * (initialCurve.X[j] - previousX) / k;
                    modifiedCurve.AppendVector(x, initialCurve[x]);

                    return LoopAction.Continue;
                });

                previousX = initialCurve.X[j];

                return LoopAction.Continue;
            });
        }
        
        /// <summary>
        /// Accessor for integralI at time t for component i.
        /// Retrieve either cached value or compute explicitly the integral.
        /// Handle the extrapolation of the integral.
        /// </summary>
        /// <remarks> Corresponds to Iii in the theory guide.</remarks>
        protected void GetIntegralI(Vector vout, int i, double t)
        {
            if (fIntegralI[i] != null && t <= fIntegralI[i].LastX())
            {
                vout.Assign(fIntegralI[i][t]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector sigma = GetSigmaCurve(i).LastY();
                Vector vol = cache.Get(sigma * sigma);
                Vector alpha = cache.Get();
                GetAlpha(alpha, i);
                ExplicitIntegration(vout, t, fIntegralI[i], vol, alpha);
            }
        }

        /// <summary>
        /// Accessor for integralU at time t for component i.
        /// Retrieve either cached value or compute explicitly the integral.
        /// Handle the extrapolation of the integral.
        /// The integral is \int_0^t{\sigma(s)^2 s ds} = \int_0^t_i{\sigma(s)^2 s ds}+\sigma(t_i)^2\int_t_i^2{s ds}
        /// Where t_i is the last value for the volatility.
        /// </summary>
        protected void GetIntegralU(Vector vout, int i, double t)
        {
            if (fIntegralI[i] != null && t <= fIntegralI[i].LastX())
            {
                vout.Assign(fIntegralI[i][t]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector sigma = GetSigmaCurve(i).LastY();
                Vector vols = cache.Get(sigma * sigma);
                ExplicitIntegrationUIntegral(vout, t, fIntegralI[i], vols);
            }
        }

        /// <summary>
        /// Accessor for integralH at time t for component i.
        /// Retrieve either cached value or compute explicitly the integral.
        /// Handle the extrapolation of the integral.
        /// </summary>
        protected void GetIntegralH(Vector vout, int i, double t)
        {
            if (fIntegralH[i] != null && t <= fIntegralH[i].LastX())
            {
                vout.Assign(fIntegralH[i][t]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector sigma = GetSigmaCurve(i).LastY();
                Vector alpha = cache.Get();
                GetAlpha(alpha, i);
                ExplicitIntegration(vout, t, fIntegralH[i], sigma, alpha);
            }
        }

        /// <summary>
        /// Accessor for integralK at time t for component i.
        /// Retrieve either cached value or compute explicitly the integral.
        /// Handle the extrapolation of the integral.
        /// </summary>
        protected void GetIntegralK(Vector vout, int i, double t)
        {
            if (fIntegralK[i] != null && t <= fIntegralK[i].LastX())
            {
                vout.Assign(fIntegralK[i][t]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector vol = cache.Get(GetSigmaCurve(i).LastY() * fLastFXVol);
                Vector alpha = cache.Get();
                GetAlpha(alpha, i);
                ExplicitIntegration(vout, t, fIntegralK[i], vol, alpha);
            }
        }

        /// <summary>
        /// Initialise and cache the quanto correction if needed.
        /// Numerical integration is skipped when volatility and FX volatility are constant.
        /// </summary>
        private void ComputeQuantoCorrection(String baseCcycode)
        {
            using (var cache = Vector.Cache(fParent.NumScenarios))
            {
                // Quanto correction required for interest rate currency different from the base currency
                bool allCorrelationsZero = true;
                for (int i = 0; i < GetDimension(); ++i)
                {
                    if (GetQuantoFXCorrelation(i) != 0.0)
                    {
                        allCorrelationsZero = false;
                    }
                }

                fIsQuantoCorrection = !allCorrelationsZero &&
                                      !GetQuantoFXVolatility().IsZero() &&
                                      fPriceFactor != null && ((InterestRate)fPriceFactor).GetCurrency() != baseCcycode;

                if (!fIsQuantoCorrection)
                    return; // No quanto correction needed

                RateVectorCurve quantoFxVol;
                if (GetQuantoFXVolatility().Type == CurveType.Instantaneous)
                {
                    quantoFxVol = GetQuantoFXVolatilityVec();
                }
                else
                {
                    // Calculate instantaneous curve
                    quantoFxVol = new RateVectorCurve(fParent.NumScenarios, VectorType.Double, (type, size) => cache.Get());
                    if (!CurveUtils.MeanCurveToCurve(GetQuantoFXVolatilityVec(), quantoFxVol, true)) // this may modify meanCurve as well as curve
                        throw new AnalyticsException(string.Format("Failed to calculate instantaneous Quanto_FX_Volatility curve from integrated curve for {0}", GetKey()));
                }

                // Cache last value on curve to perform integration later
                fLastFXVol = quantoFxVol.LastY();

                Vector alpha = cache.Get();
                Vector resIntegral = cache.Get();
                fIntegralK = new List<RateVectorCurve>();
                VectorAllocation.AllocateFunc vectorAllocator = GetVectorAllocator();
                for (int i = 0; i < GetDimension(); i++)
                {
                    // QuantoCorrection will be computed on demand when both sigma and FXVol are constant or Quanto correlation is zero
                    if (quantoFxVol.X.Count == 1 && IsConstantSigma(i) || GetQuantoFXCorrelation(i) == 0.0)
                    {
                        fIntegralK.Add(null);
                        continue;
                    }

                    // Build deterministic curve only if sigma or fxVol is not constant
                    fIntegralK.Add(new RateVectorCurve(fParent.NumScenarios, VectorType.Double, vectorAllocator));
                    fIntegralK[i].Add(GetSigmaCurve(i));
                    fIntegralK[i].Add(quantoFxVol);

                    var modifiedCurve = new RateVectorCurve(fParent.NumScenarios, VectorType.Double, (type, size) => cache.Get());

                    // Create a modified curve containing more (or as many) points. The distance between two points 
                    // is no more than 30 / 365 i.e. a month in our time grid. This is required to get relatively close 
                    // points when calculating the integrals and then interpolating the curve in GetValue().
                    // NOTE: MONTH_IN_YEARS is not used here to maximize the probability of not having to interpolate 
                    // the integrals calculated based on that curve, when GetValue() is called.
                    AddMorePointsToCurve(modifiedCurve, fIntegralK[i],
                                              CalcUtils.DAY_IN_YEARS * CalcUtils.DAYS_IN_MONTH);

                    Debug.Assert(modifiedCurve.X[0] == 0.0,
                                 "The first point in the modified sigma curve must be at time 0.0.");

                    GetAlpha(alpha, i);
                    var parameters = new IntegrandParameters
                    {
                        fAlpha1 = alpha,
                        fT = 0.0,
                        fCurve1 = GetSigmaCurve(i),
                        fCurve2 = quantoFxVol,
                    };

                    fIntegralK[i].Clear();

                    // Points in 0.0 required for interpolation.
                    fIntegralK[i].AppendVector(0.0, 0.0);

                    for (int j = 1; j < modifiedCurve.Count; ++j)
                    {
                        CorrectionFactorParameters correctionFactor = GetCorrectionFactor(cache.Get, modifiedCurve.X[j - 1], modifiedCurve.X[j], alpha);
                        parameters.fT = correctionFactor.T;
                        IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandI1, parameters, resIntegral,
                                                                 modifiedCurve.X[j - 1], modifiedCurve.X[j],
                                                                 CalcUtils.SMALL, 5);
                        fIntegralK[i].AppendVector(modifiedCurve.X[j], resIntegral[0] + correctionFactor.CorrectionFactor * fIntegralK[i].LastY());
                    }
                }
            }
        }

        /// <summary>
        /// Integrand Parameters.
        /// </summary>
        [Serializable]
        protected struct IntegrandParameters
        {
            public Vector fAlpha1;
            public Vector fAlpha2;
            public double fT;
            public RateVectorCurve fCurve1;
            public RateVectorCurve fCurve2;
        }

        /// <summary>
        /// Correction factor Parameters.
        /// </summary>
        protected struct CorrectionFactorParameters
        {
            /// <summary>
            /// Fill the struct with the parameter values.
            /// </summary>
            public CorrectionFactorParameters(Vector correctionFactor, double t)
                : this()
            {
                CorrectionFactor = correctionFactor;
                T = t;
            }

            /// <summary>
            /// Correction to compensate for the differences between the implementation of the one and two factor models.
            /// </summary>
            public Vector CorrectionFactor { get; private set; }

            /// <summary>
            /// Time parameter needed for the one factor model. Set to zero for the two factor model.
            /// </summary>
            public double T { get; private set; }
        }

        /// <summary>
        /// Correction factor Parameters.
        /// </summary>
        protected struct OUNextPointComputationParameters
        {
            /// <summary>
            /// Fill the struct with the parameter values.
            /// </summary>
            public OUNextPointComputationParameters(bool isPathDependant, int numDim)
            {
                IsPathDependant = isPathDependant;
                NormalDraw = new Vector[numDim];
                CurrentProcess = new Vector[numDim];
                Dt = 0;
                T = 0;
                PreviousCovariance = null;
                PreviousVariance = new Vector[numDim];
            }

            /// <summary>
            /// Does the process depends on its previous path?
            /// </summary>
            public bool IsPathDependant { get; private set; }

            /// <summary>
            /// Time parameter.
            /// </summary>
            public double T { get; set; }

            /// <summary>
            /// Delta time parameter.
            /// </summary>
            public double Dt { get; set; }

            /// <summary>
            /// Normal draw of the process
            /// </summary>
            public Vector[] NormalDraw { get; set; }

            /// <summary>
            /// Current value of the stochastic process
            /// </summary>
            public Vector[] CurrentProcess { get; set; }

            /// <summary>
            /// Time parameter.
            /// </summary>
            public Vector PreviousCovariance { get; set; }

            /// <summary>
            /// Delta time parameter.
            /// </summary>
            public Vector[] PreviousVariance { get; set; }
        }
    }

    /// <summary>
    /// Base class for the two Hull-White 1 factor interest rate models.
    /// </summary>
    [Serializable]
    public abstract class HullWhite1FactorInterestRateModelBase : GaussianHJMModel
    {
        protected HullWhite1FactorModelParameters fModelParameters;

        /// <summary>
        /// Initializes a new instance of the <see cref="HullWhite1FactorImpliedInterestRateModel"/> class.
        /// </summary>
        protected HullWhite1FactorInterestRateModelBase()
        {
            // The HullWhite1FactorImpliedInterestRateModel replaces this with a HullWhite1FactorModelParameters price factor
            fModelParameters = new FakeHullWhite1FactorModelParameters(() => fParent.NumScenarios);
        }

        /// <summary>
        /// Market Price of Risk.
        /// </summary>
        /// <remarks>
        /// Lambda is stored directly on the implied model since it does not change under stress.
        /// </remarks>
        public double Lambda
        {
            get;
            set;
        }

        /// <summary>
        /// One-factor model has dimension 1.
        /// </summary>
        protected override int Dimension
        {
            get
            {
                return 1;
            }
        }

        /// <summary>
        /// Validate model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            string modelKey = GetKey();
            HullWhiteParameterValidation.ValidateVolatility(fModelParameters.Sigma, "Sigma", errors, modelKey);
            fModelParameters.Alpha = HullWhiteParameterValidation.GetValidMeanReversion(fModelParameters.Alpha, "Alpha", errors, modelKey);
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (HullWhite1FactorInterestRateModelBase)to;
            fModelParameters.CopyTo(obj.fModelParameters);
            obj.Lambda = this.Lambda;
        }

        /// <summary>
        /// Get volatility parameter.
        /// </summary>
        /// <remarks>Implementation of IHullWhiteParameters.</remarks>
        public double GetConstantSigma()
        {
            if (IsConstantSigma(0))
                return fModelParameters.Sigma.Y[0];

            return 0.0;
        }

        /// <inheritdoc />
        protected override double GetLambda(int i)
        {
            Debug.Assert(i == 0, "i should be 0");
            return Lambda;
        }

        /// <inheritdoc />
        protected override VolCurve GetQuantoFXVolatility()
        {
            return fModelParameters.Quanto_FX_Volatility;
        }

        /// <inheritdoc />
        protected override RateVectorCurve GetQuantoFXVolatilityVec()
        {
            return fModelParameters.GetQuantoFXVolatility();
        }

        /// <inheritdoc />
        protected override void PerfomHWCalc(Vector vout, Vector exponent, double t, double u)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                Vector stochasticScaling = cache.Get();
                Vector scalarExponentAdjustment = cache.Get();
                DiscountFactorExponent(0, vout, stochasticScaling, scalarExponentAdjustment, t, u);
                var negExponent = cache.Get(-(exponent + scalarExponentAdjustment));
                VectorEngine.Current.Maths.HullWhite(vout, vout, stochasticScaling, negExponent);
            }
        }

        /// <summary>
        /// Simulate stochastic processes on the grid times.
        /// </summary>
        protected override void Evolve(ScenarioGenerator generator)
        {
            using (var cache = Vector.Cache(fStochasticProcesses[0].Path().VectorSize))
            {
                int index = 0;
                TimeGridIterator tgi = generator.TimeIterator();
                tgi.Next();
               
                var ouParameters = new OUNextPointComputationParameters(generator.IsPathDependant, 1);

                ouParameters.CurrentProcess[0] = cache.GetClear();
                ouParameters.PreviousVariance[0] = cache.GetClear();
                ouParameters.PreviousCovariance = cache.GetClear();

                VectorEngine.While(
                    () => tgi.Next(),
                    () =>
                    {
                        if (generator.IsPathDependant)
                            ++index;
                        ouParameters.T = tgi.T;
                        ouParameters.Dt = generator.IsPathDependant ? tgi.Delta : ouParameters.T;

                        using (var innerCache = Vector.CacheLike(ouParameters.CurrentProcess[0]))
                        {
                            ouParameters.NormalDraw[0] = innerCache.Get(fNormalDraws[0].Normals.Y[index]);

                            OUNextPointComputation(ref ouParameters);

                            fStochasticProcesses[0].Path().AppendVector(ouParameters.T, ouParameters.CurrentProcess[0]);
                        }
                    });
            }
        }

        /// <summary>
        /// Compute the next point in the OU process.
        /// </summary>
        protected void OUNextPointComputation(ref OUNextPointComputationParameters param)
        {
            using (var cache = Vector.Cache(fParent.NumScenarios))
            {
                Vector variance = cache.Get();
                GetProcessVariance(variance, 0, param.T);

                if (param.IsPathDependant)
                {
                    Vector alpha = cache.Get();
                    GetAlpha(alpha, 0);
                    Vector expMAlphaT = cache.Get(VectorMath.Exp(-param.Dt * alpha));
                    param.CurrentProcess[0].MultiplyBy(expMAlphaT);
                    param.CurrentProcess[0].Add(VectorMath.Sqrt(VectorMath.Max(variance - expMAlphaT * expMAlphaT * param.PreviousVariance[0], 0.0)) * param.NormalDraw[0]);

                    param.PreviousVariance[0].Assign(variance);
                }
                else
                {
                    param.CurrentProcess[0].Assign(VectorMath.Sqrt(variance) * param.NormalDraw[0]);
                }
            }
        }

        /// <inheritdoc />
        protected override void GetAlpha(Vector vout, int i)
        {
            Debug.Assert(i == 0, "i should be 0");
            vout.Assign(fModelParameters.GetAlpha());
        }

        /// <inheritdoc />
        protected override RateVectorCurve GetSigmaCurve(int i)
        {
            Debug.Assert(i == 0, "i should be 0");
            return fModelParameters.GetSigma();
        }

        /// <inheritdoc />
        protected override bool IsConstantSigma(int i)
        {
            Debug.Assert(i == 0, "i should be 0");
            return fModelParameters.Sigma.Count == 1 || (fModelParameters.Sigma.Count == 2 && CalcUtils.IsTiny(fModelParameters.Sigma.Y[0] - fModelParameters.Sigma.Y[1]));
        }

        /// <inheritdoc />
        protected override double GetQuantoFXCorrelation(int i)
        {
            Debug.Assert(i == 0, "i should be 0");
            return fModelParameters.Quanto_FX_Correlation;
        }

        /// <inheritdoc />
        protected override Vector GetQuantoFXCorrelationVec(int i)
        {
            Debug.Assert(i == 0, "i should be 0");
            return fModelParameters.GetQuantoFXCorrelation();
        }

        /// <inheritdoc />
        protected override int GetDimension()
        {
            return 1;
        }

        /// <summary>
        /// Model parameters for <see cref="HullWhite1FactorInterestRateModel"/>.
        /// </summary>
        /// <remarks>
        /// This class is nested and private so that it doesn't appear in the list of price factor types.
        /// </remarks>
        [Serializable]
        private class FakeHullWhite1FactorModelParameters : HullWhite1FactorModelParameters
        {
            Func<int> fNumScens;

            public FakeHullWhite1FactorModelParameters(Func<int> numScens)
            {
                fNumScens = numScens;
            }

            /// <inheritdoc />
            protected override int GetVectorSize()
            {
                return fNumScens();
            }

            /// <inheritdoc />
            protected override bool ShouldTagVectors()
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Hull-White 1-Factor Model that stores parameters directly.
    /// </summary>
    [Serializable]
    [DisplayName("Hull White 1 Factor Interest Rate Model")]
    public class HullWhite1FactorInterestRateModel : HullWhite1FactorInterestRateModelBase
    {
        /// <summary>
        /// Mean Reversion Speed.
        /// </summary>
        public double Alpha
        {
            get
            {
                return fModelParameters.Alpha;
            }
            set
            {
                fModelParameters.Alpha = value;
            }
        }

        /// <summary>
        /// Volatility curve.
        /// </summary>
        public RateCurve Sigma
        {
            get
            {
                return fModelParameters.Sigma;
            }
            set
            {
                fModelParameters.Sigma = value;
            }
        }

        /// <summary>
        /// Quanto FX Correlation.
        /// </summary>
        public double Quanto_FX_Correlation
        {
            get
            {
                return fModelParameters.Quanto_FX_Correlation;
            }
            set
            {
                fModelParameters.Quanto_FX_Correlation = value;
            }
        }

        /// <summary>
        /// The Quanto FX Volatility.
        /// </summary>
        public VolCurve Quanto_FX_Volatility
        {
            get
            {
                return fModelParameters.Quanto_FX_Volatility;
            }
            set
            {
                fModelParameters.Quanto_FX_Volatility = value;
            }
        }

        /// <summary>
        /// Set the sigma curve to a constant value.
        /// </summary>
        internal void SetConstantSigma(double sigma)
        {
            fModelParameters.SetConstantSigma(sigma);
        }
    }

    /// <summary>
    /// Hull-White 1-Factor Model that reads its parameters from an external <see cref="HullWhite1FactorModelParameters"/> price factor.
    /// The model registers a dependency on this parameters price factor.
    /// </summary>
    [Serializable]
    [DisplayName("Hull White 1 Factor Implied Interest Rate Model")]
    public class HullWhite1FactorImpliedInterestRateModel : HullWhite1FactorInterestRateModelBase
    {
        /// <inheritdoc />
        public override void RegisterDependent(PriceFactorList priceFactorList)
        {
            fModelParameters = priceFactorList.Register<HullWhite1FactorModelParameters>(fID);
        }
    }

     /// <summary>
    /// Base class for the two Hull-White 1 factor interest rate models.
    /// </summary>
    [Serializable]
    public abstract class HullWhite2FactorInterestRateModelBase : GaussianHJMModel, ICorrelatedNormalCoefficients
    {
        protected HullWhite2FactorModelParameters fModelParameters;

        [NonSerialized]
        private RateVectorCurve fIntegralJCross = null;

        [NonSerialized]
        private List<RateVectorCurve> fIntegralICross = null;

        [NonSerialized]
        private RateVectorCurve fIntegralV = null;

        [NonSerialized]
        private RateVectorCurve fIntegralUCross = null;

        /// <summary>
        /// Initializes a new instance of the <see cref="HullWhite2FactorInterestRateModelBase"/> class.
        /// </summary>
        protected HullWhite2FactorInterestRateModelBase()
        {
            fModelParameters = new FakeHullWhite2FactorModelParameters(() => fParent.NumScenarios);
        }

        /// <summary>
        /// Market Price of Risk for factor 1.
        /// </summary>
        /// <remarks>
        /// Lambda_1 is stored directly on the implied model since it does not change under stress.
        /// </remarks>
        public double Lambda_1
        {
            get;
            set;
        }

        /// <summary>
        /// Market Price of Risk for factor 2.
        /// </summary>
        /// <remarks>
        /// Lambda_2 is stored directly on the implied model since it does not change under stress.
        /// </remarks>
        public double Lambda_2
        {
            get;
            set;
        }

        /// <summary>
        /// Two-factor model has dimension 2.
        /// </summary>
        protected override int Dimension
        {
            get
            {
                return 2;
            }
        }

        /// <summary>
        /// Validate model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            string modelKey = GetKey();
            HullWhiteParameterValidation.ValidateVolatility(fModelParameters.Sigma_1, "Sigma_1", errors, modelKey);
            fModelParameters.Alpha_1 = HullWhiteParameterValidation.GetValidMeanReversion(fModelParameters.Alpha_1, "Alpha_1", errors, modelKey);
            HullWhiteParameterValidation.ValidateVolatility(fModelParameters.Sigma_2, "Sigma_2", errors, modelKey);
            fModelParameters.Alpha_2 = HullWhiteParameterValidation.GetValidMeanReversion(fModelParameters.Alpha_2, "Alpha_2", errors, modelKey);
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (HullWhite2FactorInterestRateModelBase)to;
            fModelParameters.CopyTo(obj.fModelParameters);
            obj.Lambda_1                = this.Lambda_1;
            obj.Lambda_2                = this.Lambda_2;
        }

        /// <summary>
        /// Sets the correlation coefficients for the Correlations Calibration using the 
        /// single factor method applied (with Use_Averaging == Yes) to the first correlated normal (F1).
        /// The second correlated normal (F2) is idiosyncratic.
        /// </summary>
        /// <remarks>Temporary solution for MedioBanca.</remarks>
        public void CalculateCoefficients(IStatistics statistics, Type priceFactorType, RiskFactorList modelCorrelatedNormals, List<int> modelCorrelatedNormalIndexes, CoefficientMatrix coefficientMatrix)
        {
            CorrelationsCalibration.SingleFactor(this, statistics, priceFactorType, modelCorrelatedNormalIndexes[0], coefficientMatrix, true);
        }

        /// <inheritdoc />
        protected override double GetLambda(int i)
        {
            Debug.Assert(0 <= i && i <= 1, "i should be 0 or 1");

            switch (i)
            {
                case 0:
                    return Lambda_1;

                case 1:
                    return Lambda_2;

                default:
                    throw new ArgumentException("i should be 0 or 1", "i");
            }
        }

        /// <summary>
        /// Integrand function for the extra term in the alpha_i=0, alpha_j!=0 or the opposite case.
        /// This integrand is sigma_1(s)*sigma_2(s)*s*exp(-alpha*(s-t))
        /// </summary>
        protected void IntegrandIOneAlphaZero(double s, IntegrandParameters integrandParameters, Vector vout)
        {
            vout.Assign(integrandParameters.fCurve1[s] * integrandParameters.fCurve2[s] * s * VectorMath.Exp((integrandParameters.fAlpha1 + integrandParameters.fAlpha2) * (s - integrandParameters.fT)));
        }

        /// <summary>
        /// Integrand function for the extra term in the alpha_i=alpha_j=0 case.
        /// This integrand is sigma_1(s)*sigma_2(s)*s
        /// </summary>
        protected void IntegrandUCross(double s, IntegrandParameters integrandParameters, Vector vout)
        {
            vout.Assign(integrandParameters.fCurve1[s] * integrandParameters.fCurve2[s] * s);
        }

        /// <inheritdoc />
        protected override void ComputeDeterministicIntegrals()
        {
            base.ComputeDeterministicIntegrals();

            using (var cache = Vector.Cache(fParent.NumScenarios, VectorType.Double))
            {
                fIntegralICross = new List<RateVectorCurve>();

                // Constant sigma case will be computed on demand
                if (!(IsConstantSigma(0) && IsConstantSigma(1)))
                {
                    Vector alpha1 = cache.Get();
                    GetAlpha(alpha1, 0);
                    Vector alpha2 = cache.Get();
                    GetAlpha(alpha2, 1);

                    Vector alpha1Zero = CalcUtils.IsTinyReversionRate(cache, alpha1);
                    Vector alpha2Zero = CalcUtils.IsTinyReversionRate(cache, alpha2);

                    fIntegralJCross = new RateVectorCurve(fParent.NumScenarios, VectorType.Double);

                    if (alpha1Zero.MaxElement() > 0.0)
                    {
                        if (alpha2Zero.MaxElement() > 0.0)
                            fIntegralUCross = new RateVectorCurve(fParent.NumScenarios, VectorType.Double);
                        else
                            fIntegralV = new RateVectorCurve(fParent.NumScenarios, VectorType.Double);
                    }
                    else if (alpha2Zero.MaxElement() > 0.0)
                        fIntegralV = new RateVectorCurve(fParent.NumScenarios, VectorType.Double);

                    for (int i = 0; i < GetDimension(); ++i)
                    {
                        fIntegralICross.Add(new RateVectorCurve(fParent.NumScenarios, VectorType.Double));

                        // Add curves to get union of time points
                        fIntegralJCross.Add(GetSigmaCurve(i));
                    }

                    var modifiedJointSigmaCurve = new RateVectorCurve(fParent.NumScenarios, VectorType.Double, (type, size) => cache.Get());

                    // Create a modified curve containing more (or as many) points. The distance between two points 
                    // is no more than 30 / 365 i.e. a month in our time grid. This is required to get relatively close 
                    // points when calculating the integrals with Adaptive Simpson's rule.
                    // NOTE: MONTH_IN_YEARS is not used here to maximize the probability of not having to interpolate 
                    // the integrals calculated based on that curve, when GetValue() is called.
                    AddMorePointsToCurve(modifiedJointSigmaCurve, fIntegralJCross, CalcUtils.DAY_IN_YEARS * CalcUtils.DAYS_IN_MONTH);

                    Debug.Assert(modifiedJointSigmaCurve.X[0] == 0.0,
                        "The first point in the modified sigma curve must be at time 0.0.");

                    Vector resIntegral = cache.Get();
                    var parameters = new IntegrandParameters
                    {
                        fAlpha1 = alpha1,
                        fAlpha2 = alpha2,
                        fT = 0,
                        fCurve1 = GetSigmaCurve(0),
                        fCurve2 = GetSigmaCurve(1)
                    };

                    for (int i = 0; i < GetDimension(); ++i)
                    {
                        // Points in 0.0 required for interpolation.
                        fIntegralICross[i].AppendVector(0.0, 0.0);
                    }

                    fIntegralJCross.Clear();
                    fIntegralJCross.AppendVector(0.0, 0.0);

                    if (fIntegralUCross != null)
                    {
                        fIntegralUCross.AppendVector(0.0, 0.0);
                    }
                    else if (fIntegralV != null)
                    {
                        fIntegralV.AppendVector(0.0, 0.0);
                    }

                    for (int j = 1; j < modifiedJointSigmaCurve.Count; ++j)
                    {
                        double t = modifiedJointSigmaCurve.X[j];
                        CorrectionFactorParameters correctionFactor1 = GetCorrectionFactor(cache.Get,
                            modifiedJointSigmaCurve.X[j - 1], t, alpha1);
                        CorrectionFactorParameters correctionFactor2 = GetCorrectionFactor(cache.Get,
                            modifiedJointSigmaCurve.X[j - 1], t, alpha2);
                        parameters.fT = correctionFactor1.T;
                        parameters.fT = correctionFactor2.T;

                        IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandJ, parameters, resIntegral,
                            modifiedJointSigmaCurve.X[j - 1], modifiedJointSigmaCurve.X[j], CalcUtils.SMALL, 5);
                        fIntegralJCross.AppendVector(t, resIntegral[0] +
                                              correctionFactor1.CorrectionFactor * correctionFactor2.CorrectionFactor * fIntegralJCross.LastY());

                        IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandI1, parameters, resIntegral,
                            modifiedJointSigmaCurve.X[j - 1], modifiedJointSigmaCurve.X[j], CalcUtils.SMALL, 5);
                        fIntegralICross[0].AppendVector(t, resIntegral[0] +
                                                 correctionFactor1.CorrectionFactor * fIntegralICross[0].LastY());

                        IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandI2, parameters, resIntegral,
                            modifiedJointSigmaCurve.X[j - 1], modifiedJointSigmaCurve.X[j], CalcUtils.SMALL, 5);
                        fIntegralICross[1].AppendVector(t, resIntegral[0] +
                                                 correctionFactor2.CorrectionFactor * fIntegralICross[1].LastY());

                        // Small alpha(s) limiting cases need extra integrals.
                        if (fIntegralUCross != null)
                        {
                            IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandUCross, parameters, resIntegral,
                            modifiedJointSigmaCurve.X[j - 1], modifiedJointSigmaCurve.X[j], CalcUtils.SMALL, 5);
                            fIntegralUCross.AppendVector(t, resIntegral[0] + fIntegralUCross.LastY());
                        }
                        else if (fIntegralV != null)
                        {
                            // This case has one of the alphas zero, I multiply by both correction factors as one of 
                            // them is going to be equal to 1
                            IntegrationUtils<IntegrandParameters>.SimpsonAdaptiveQuadrature(IntegrandIOneAlphaZero, parameters, resIntegral,
                                modifiedJointSigmaCurve.X[j - 1], modifiedJointSigmaCurve.X[j], CalcUtils.SMALL, 5);
                            fIntegralV.AppendVector(t, resIntegral[0] + correctionFactor1.CorrectionFactor * correctionFactor2.CorrectionFactor * fIntegralV.LastY());
                        }
                    }
                }
                else
                {
                    fIntegralICross.Add(null);
                    fIntegralICross.Add(null);
                }
            }
        }

        /// <summary>
        /// Simulate stochastic processes on the grid times.
        /// </summary>
        protected override void Evolve(ScenarioGenerator generator)
        {
            bool isPathDependant = generator.IsPathDependant;
            
            using (var cache = Vector.Cache(fStochasticProcesses[0].Path().VectorSize))
            {
                var ouParameters = new OUNextPointComputationParameters(isPathDependant, 2);

                ouParameters.CurrentProcess[0] = cache.GetClear();
                ouParameters.CurrentProcess[1] = cache.GetClear();

                ouParameters.NormalDraw[0] = cache.Get();
                ouParameters.NormalDraw[1] = cache.Get();

                ouParameters.PreviousVariance[0] = cache.GetClear();
                ouParameters.PreviousVariance[1] = cache.GetClear();

                ouParameters.PreviousCovariance = cache.GetClear();

                int index = 0;
                TimeGridIterator tgi = generator.TimeIterator();
                tgi.Next();

                while (tgi.Next())
                {
                    if (isPathDependant)
                        ++index;

                    ouParameters.T = tgi.T;
                    ouParameters.Dt = generator.IsPathDependant ? tgi.Delta : ouParameters.T;
                    ouParameters.NormalDraw[0].Assign(fNormalDraws[0].Normals.Y[index]);
                    ouParameters.NormalDraw[1].Assign(fNormalDraws[1].Normals.Y[index]);

                    OUNextPointComputation(ref ouParameters);

                    fStochasticProcesses[0].Path().AppendVector(ouParameters.T, ouParameters.CurrentProcess[0]);
                    fStochasticProcesses[1].Path().AppendVector(ouParameters.T, ouParameters.CurrentProcess[1]);
                }
            }
        }

        /// <summary>
        /// Compute the next point in the OU process.
        /// </summary>
        protected void OUNextPointComputation(ref OUNextPointComputationParameters param)
        {
            using (var cache = Vector.Cache(fParent.NumScenarios))
            {
                Vector variance0 = cache.Get();
                GetProcessVariance(variance0, 0, param.T);
                Vector variance1 = cache.Get();
                GetProcessVariance(variance1, 1, param.T);

                Vector alpha1 = cache.Get();
                GetAlpha(alpha1, 0);
                Vector alpha2 = cache.Get();
                GetAlpha(alpha2, 1);

                Vector expMAlphaT0 = cache.Get(VectorMath.Exp(-param.Dt * alpha1));
                Vector expMAlphaT1 = cache.Get(VectorMath.Exp(-param.Dt * alpha2));
                Vector expMAlphaT01 = cache.Get(expMAlphaT0 * expMAlphaT1);
                Vector integralJCross = cache.Get();
                GetIntegralJCross(integralJCross, param.T);
                Vector covariance = cache.Get(fModelParameters.Correlation * integralJCross);

                // Define C_{11} = rootDeltaVariance0
                Vector rootDeltaVariance0 = cache.Get(VectorMath.Sqrt(VectorMath.Max(variance0 - expMAlphaT0 * expMAlphaT0 * param.PreviousVariance[0], 0.0)));

                // Define C_{12} = deltaCovariance
                Vector deltaCovariance = cache.Get(covariance - expMAlphaT01 * param.PreviousCovariance);

                // Define C_{12}/\Sqrt{C_{11}} = deltaCholeskyCross
                Vector deltaCholeskyCross = cache.Get(0.0);

                // Avoid NaN, deltaCholeskyCross should be zero in this case.
                Vector divide = cache.Get(VectorMath.Max(rootDeltaVariance0, deltaCovariance));
                deltaCholeskyCross.AssignConditional(divide, deltaCovariance / rootDeltaVariance0, 0.0);

                // Define C_{22} = DeltaVariance1
                Vector deltaVariance1 = cache.Get(variance1 - expMAlphaT1 * expMAlphaT1 * param.PreviousVariance[1]);

                // Use square root of covariance matrix to simulate process vector from previousTime to time
                if (param.IsPathDependant)
                {
                    param.CurrentProcess[0].MultiplyBy(expMAlphaT0);
                    param.CurrentProcess[0].Add(rootDeltaVariance0 * param.NormalDraw[0]);
                    param.CurrentProcess[1].MultiplyBy(expMAlphaT1);
                    param.CurrentProcess[1].Add(deltaCholeskyCross * param.NormalDraw[0] +
                        VectorMath.Sqrt(VectorMath.Max(deltaVariance1 - deltaCholeskyCross * deltaCholeskyCross, 0.0)) * param.NormalDraw[1]);
                    param.PreviousVariance[0].Assign(variance0);
                    param.PreviousVariance[1].Assign(variance1);
                    param.PreviousCovariance.Assign(covariance);
                }
                else
                {
                    param.CurrentProcess[0].AssignProduct(rootDeltaVariance0, param.NormalDraw[0]);
                    param.CurrentProcess[1].Assign(deltaCholeskyCross * param.NormalDraw[0] +
                        VectorMath.Sqrt(VectorMath.Max(deltaVariance1 - deltaCholeskyCross * deltaCholeskyCross, 0.0)) * param.NormalDraw[1]);
                }
            }
         }

         /// <summary>
        /// Compute cross term of deterministic and stochastic components of the discount factor at time t for maturity u.
        /// </summary>
        protected override void DiscountFactorExponentCrossTerm(Vector driftExponent, double t, double u)
        {
            using (var cache = Vector.CacheLike(driftExponent))
            {
                Vector alpha1 = cache.Get();
                GetAlpha(alpha1, 0);
                Vector alpha2 = cache.Get();
                GetAlpha(alpha2, 1);

                Vector alpha1Zero = CalcUtils.IsTinyReversionRate(cache, alpha1);
                Vector alpha2Zero = CalcUtils.IsTinyReversionRate(cache, alpha2);

                Vector alpha1NonZero = cache.Get(alpha1Zero <= 0.0);
                Vector alpha2NonZero = cache.Get(alpha2Zero <= 0.0);

                driftExponent.Clear();

                Vector alphasBothNonZero = cache.Get(alpha1Zero + alpha2Zero <= 0.0);
                if (alphasBothNonZero.MaxElement() > 0)
                {
                    // alpha0 > 0, alpha1 > 0
                    Vector sumCrossTerm = cache.Get(0.0);
                    Vector overExpAlphaut = cache.Get(1.0);
                    Vector alpha = cache.Get();
                    Vector overExput = cache.Get();
                    Vector integralICross = cache.Get();
                    Vector integralJCross = cache.Get();

                    for (int i = 0; i < GetDimension(); ++i)
                    {
                        GetAlpha(alpha, i);
                        overExput.Assign(VectorMath.Exp(alpha * -(u - t)));

                        overExpAlphaut.MultiplyBy(overExput);

                        GetIntegralICross(integralICross, i, t);
                        sumCrossTerm.Add((1 - overExput) * integralICross);
                    }

                    GetIntegralJCross(integralJCross, t);
                    sumCrossTerm.Add(integralJCross * (overExpAlphaut - 1));
                    driftExponent.AssignConditional(alphasBothNonZero, sumCrossTerm / (alpha1 * alpha2), driftExponent);
                }

                Vector alpha1NonZeroAlpha2Zero = cache.Get(alpha1Zero + alpha2NonZero <= 0.0);
                if (alpha1NonZeroAlpha2Zero.MaxElement() > 0)
                {
                    // alpha0 > 0, alpha1 = 0
                    GetCrossTermOneAlphaZero(driftExponent, alpha1NonZeroAlpha2Zero, t, u, 1, 0);
                }

                Vector alpha1ZeroAlpha2NonZero = cache.Get(alpha1NonZero + alpha2Zero <= 0.0);
                if (alpha1ZeroAlpha2NonZero.MaxElement() > 0)
                {
                    // alpha0 = 0, alpha1 > 0
                    GetCrossTermOneAlphaZero(driftExponent, alpha1ZeroAlpha2NonZero, t, u, 0, 1);
                }

                Vector alphasBothZero = cache.Get(alpha1NonZero + alpha2NonZero <= 0.0);
                if (alphasBothZero.MaxElement() > 0)
                {
                    // alpha0 = 0, alpha1 = 0
                    GetCrossTermBothAlphasZero(driftExponent, alphasBothZero, t, u);
                }

                // Multiply the cross term by the correlation and divide by two
                driftExponent.MultiplyBy(fModelParameters.Correlation);
            }
        }

        /// <inheritdoc />
        protected override void GetAlpha(Vector vout, int i)
        {
            Debug.Assert(0 <= i && i <= 1, "i should be 0 or 1");

            vout.Assign(fModelParameters.GetAlpha(i));
        }

        /// <inheritdoc />
        protected override RateVectorCurve GetSigmaCurve(int i)
        {
            Debug.Assert(0 <= i && i <= 1, "i should be 0 or 1");

            return fModelParameters.GetSigma(i);
        }

        /// <inheritdoc />
        protected override bool IsConstantSigma(int i)
        {
            Debug.Assert(0 <= i && i <= 1, "i should be 0 or 1");

            if (i < 0 || i > 1)
                throw new ArgumentException("i should be 0 or 1", "i");

            RateVectorCurve sigmaCurve = GetSigmaCurve(1);

            if (sigmaCurve.Count == 1)
                return true;

            if (sigmaCurve.Count == 2)
            {
                using (var cache = Vector.Cache(fParent.NumScenarios))
                {
                    Vector difference = cache.Get(VectorMath.Abs(sigmaCurve.Y[0] - sigmaCurve.Y[1]));
                    if (CalcUtils.IsTiny(difference.MaxElement()))
                        return true;
                }
            }

            return false;
        }

        /// <inheritdoc />
        protected override double GetQuantoFXCorrelation(int i)
        {
            Debug.Assert(0 <= i && i <= 1, "i should be 0 or 1");

            switch (i)
            {
                case 0:
                    return fModelParameters.Quanto_FX_Correlation_1;

                case 1:
                    return fModelParameters.Quanto_FX_Correlation_2;

                default:
                    throw new ArgumentException("i should be 0 or 1", "i");
            }
        }

        /// <inheritdoc />
        protected override Vector GetQuantoFXCorrelationVec(int i)
        {
            Debug.Assert(0 <= i && i <= 1, "i should be 0 or 1");
            return fModelParameters.GetQuantoFXCorrelation(i);
        }

        /// <inheritdoc />
        protected override int GetDimension()
        {
            return 2;
        }

        /// <inheritdoc />
        protected override VolCurve GetQuantoFXVolatility()
        {
            return fModelParameters.Quanto_FX_Volatility;
        }

        /// <inheritdoc />
        protected override RateVectorCurve GetQuantoFXVolatilityVec()
        {
            return fModelParameters.GetQuantoFXVolatility();
        }

        /// <summary>
        /// Calculate vols *\int_0^t { s * \exp{\alpha_j(s-t) ds}.
        /// If integral is null, the vols is constant for s=0 to t.
        /// Otherwise, the extrapolation from last time point to t is added to last value on integral.
        /// </summary>
        protected void ExplicitIntegrationVIntegral(Vector result, double t, RateVectorCurve integral, Vector vols, Vector alpha)
        {
            double begin = 0.0;
            result.Assign(0.0);

            if (integral != null)
            {
                begin = integral.LastX();
                result.Assign(integral.LastY());
            }

            // Append any extra contributions from the flat extrapolation past the last point of the term structure.
            result.Add((vols / VectorMath.Pow(alpha, 2)) * (t * alpha + VectorMath.Exp(alpha * (begin - t)) * (1 - begin * alpha) - 1));
        }

        /// <summary>
        /// Accessor for the extra term that appears in the alpha_i=0, alpha_j!=0 for the cross term.
        /// Retrieve either cached value or compute explicitly the integral.
        /// </summary>
        protected void GetIntegralV(Vector vout, double t, int j)
        {
            if (fIntegralV != null && t <= fIntegralV.LastX())
            {
                vout.Assign(fIntegralV[t]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector vols = cache.Get(GetSigmaCurve(0).LastY() * GetSigmaCurve(1).LastY());
                Vector alpha = cache.Get();
                GetAlpha(alpha, j);
                ExplicitIntegrationVIntegral(vout, t, fIntegralV, vols, alpha);
            }
        }

        /// <summary>
        /// Accessor for the extra term that appears in the alpha_i=alpha_j=0 for the cross term.
        /// Retrieve either cached value or compute explicitly the integral.
        /// </summary>
        protected void GetIntegralUCross(Vector vout, double t)
        {
            if (fIntegralUCross != null && t <= fIntegralUCross.LastX())
            {
                vout.Assign(fIntegralUCross[t]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector vols = cache.Get(GetSigmaCurve(0).LastY() * GetSigmaCurve(1).LastY());
                ExplicitIntegrationUIntegral(vout, t, fIntegralUCross, vols);
            }
        }

        /// <summary>
        /// Compute cross term of deterministic and stochastic components of the discount factor 
        /// at time t for maturity u for alpha_i = 0. 
        /// Returns (A_12+A21)/2 = A_12 
        /// </summary>
        protected void GetCrossTermOneAlphaZero(Vector vout, Vector condition, double t, double u, int i, int j)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                Vector alphaj = cache.Get();
                GetAlpha(alphaj, j);
                Vector expAlphaUT = cache.Get(VectorMath.Exp(alphaj * -(u - t)));
                Vector utAlpha = cache.Get((u - t) / alphaj);
                Vector bjut = cache.Get((1 - expAlphaUT) / alphaj); // B(u-t)
                Vector integralV = cache.Get();
                GetIntegralV(integralV, t, j);
                Vector integralICrossJ = cache.Get();
                GetIntegralICross(integralICrossJ, j, t);
                Vector integralICrossI = cache.Get();
                GetIntegralICross(integralICrossI, i, t);
                vout.AssignConditional(condition, (u * bjut - utAlpha) * integralICrossJ + utAlpha * integralICrossI - bjut * integralV, vout);
            }
        }

        /// <summary>
        /// Compute cross term of deterministic and stochastic components of the discount factor 
        /// at time t for maturity u for alpha_i = 0 = alpha_j. 
        /// Returns (A_12+A21)/2
        /// </summary>
        protected void GetCrossTermBothAlphasZero(Vector vout, Vector condition, double t, double u)
        {
            using (var cache = Vector.CacheLike(vout))
            {
                Vector integralJCross = cache.Get();
                GetIntegralJCross(integralJCross, t);
                Vector integralUCross = cache.Get();
                GetIntegralUCross(integralUCross, t);
                vout.AssignConditional(condition, (u * u - t * t) * integralJCross - 2 * t * integralUCross, vout);
            }
        }

        /// <summary>
        /// Accessor for J_ij at time t.
        /// Retrieve either cached value or compute explicitly the integral.
        /// Handle the extrapolation of the integral.
        /// </summary>
        /// <remarks> J_ij = J_ji </remarks>
        protected void GetIntegralJCross(Vector vout, double t)
        {
            if (fIntegralJCross != null && t <= fIntegralJCross.LastX())
            {
                vout.Assign(fIntegralJCross[t]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector vol = cache.Get(GetSigmaCurve(0).LastY() * GetSigmaCurve(1).LastY());
                Vector alpha1 = cache.Get();
                GetAlpha(alpha1, 0);
                Vector alpha2 = cache.Get();
                GetAlpha(alpha2, 1);
                Vector exponent = cache.Get(alpha1 + alpha2);
                ExplicitIntegration(vout, t, fIntegralJCross, vol, exponent);
            }
        }

        /// <summary>
        /// Accessor for I_ij at time t.
        /// Retrieve either cached value or compute explicitly the integral.
        /// Handle the extrapolation of the integral.
        /// </summary>
        /// <remarks> Returns \int_{s=0}^{t} \sigma_i(s) * \sigma_j(s) * exp(alpha_i *(s-t)) ds. </remarks>
        protected void GetIntegralICross(Vector vout, int i, double t)
        {
            if (fIntegralICross[i] != null && t <= fIntegralICross[i].LastX())
            {
                vout.Assign(fIntegralICross[i][t]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector vol = cache.Get(GetSigmaCurve(0).LastY() * GetSigmaCurve(1).LastY());
                Vector alpha = cache.Get();
                GetAlpha(alpha, i);
                ExplicitIntegration(vout, t, fIntegralICross[i], vol, alpha);
            }
        }

        /// <summary>
        /// Model parameters for <see cref="HullWhite2FactorInterestRateModel"/>.
        /// </summary>
        /// <remarks>
        /// This class is nested and private so that it doesn't appear in the list of price factor types.
        /// </remarks>
        [Serializable]
        private class FakeHullWhite2FactorModelParameters : HullWhite2FactorModelParameters
        {
            Func<int> fNumScens;

            public FakeHullWhite2FactorModelParameters(Func<int> numScens)
            {
                fNumScens = numScens;
            }

            /// <inheritdoc />
            protected override int GetVectorSize()
            {
                return fNumScens();
            }

            /// <inheritdoc />
            protected override bool ShouldTagVectors()
            {
                return false;
            }
        }
    }

    /// <summary>
    /// Hull-White 2-Factor Model that stores its parameters directly.
    /// </summary>
    [Serializable]
    [DisplayName("Hull White 2 Factor Interest Rate Model")]
    public class HullWhite2FactorInterestRateModel : HullWhite2FactorInterestRateModelBase
    {
        /// <summary>
        /// Mean Reversion Speed for factor 1.
        /// </summary>
        public double Alpha_1
        {
            get
            {
                return fModelParameters.Alpha_1;
            }
            set
            {
                fModelParameters.Alpha_1 = value;
            }
        }

        /// <summary>
        /// Volatility curve for factor 1.
        /// </summary>
        public RateCurve Sigma_1
        {
            get
            {
                return fModelParameters.Sigma_1;
            }
            set
            {
                fModelParameters.Sigma_1 = value;
            }
        }

        /// <summary>
        /// Quanto FX Correlation for factor 1.
        /// </summary>
        public double Quanto_FX_Correlation_1
        {
            get
            {
                return fModelParameters.Quanto_FX_Correlation_1;
            }
            set
            {
                fModelParameters.Quanto_FX_Correlation_1 = value;
            }
        }

        /// <summary>
        /// Mean Reversion Speed for factor 2.
        /// </summary>
        public double Alpha_2
        {
            get
            {
                return fModelParameters.Alpha_2;
            }
            set
            {
                fModelParameters.Alpha_2 = value;
            }
        }

        /// <summary>
        /// Volatility curve for factor 2.
        /// </summary>
        public RateCurve Sigma_2
        {
            get
            {
                return fModelParameters.Sigma_2;
            }
            set
            {
                fModelParameters.Sigma_2 = value;
            }
        }

        /// <summary>
        /// Quanto FX Correlation for factor 2.
        /// </summary>
        public double Quanto_FX_Correlation_2
        {
            get
            {
                return fModelParameters.Quanto_FX_Correlation_2;
            }
            set
            {
                fModelParameters.Quanto_FX_Correlation_2 = value;
            }
        }

        /// <summary>
        /// Correlation between factor 1 and factor 2.
        /// </summary>
        public double Correlation
        {
            get
            {
                return fModelParameters.Correlation;
            }
            set
            {
                fModelParameters.Correlation = value;
            }
        }

        /// <summary>
        /// The Quanto FX Volatility.
        /// </summary>
        public VolCurve Quanto_FX_Volatility
        {
            get
            {
                return fModelParameters.Quanto_FX_Volatility;
            }
            set
            {
                fModelParameters.Quanto_FX_Volatility.Assign(value);
            }
        }
    }

    /// <summary>
    /// Hull-White 2-Factor Model that reads its parameters from an external <see cref="HullWhite2FactorModelParameters"/> price factor.
    /// The model registers a dependency on this parameters price factor.
    /// </summary>
    [Serializable]
    [DisplayName("Hull White 2 Factor Implied Interest Rate Model")]
    public class HullWhite2FactorImpliedInterestRateModel : HullWhite2FactorInterestRateModelBase
    {
        /// <inheritdoc />
        public override void RegisterDependent(PriceFactorList priceFactorList)
        {
            fModelParameters = priceFactorList.Register<HullWhite2FactorModelParameters>(fID);
        }
    }

    /// <summary>
    /// Model for <see cref="HullWhite1FactorModelParameters"/>
    /// </summary>
    [Serializable]
    public abstract class HullWhite1FactorModelParametersModelBase : GenericModel<HullWhite1FactorModelParameters>
    {
        /// <summary>
        /// Get alpha at time t.
        /// </summary>
        public abstract void GetAlpha(Vector vout, double t);

        /// <summary>
        /// Get sigma at time t for maturity time u.
        /// </summary>
        public abstract void GetSigma(Vector vout, double t, double u);
    }

    /// <summary>
    /// Model for <see cref="HullWhite1FactorModelParameters"/> to assist rebootstrapping
    /// of Hull-White Model parameters.
    /// </summary>
    [Serializable]
    public class CalibrationHullWhite1FactorModelParameters : HullWhite1FactorModelParametersModelBase
    {
        private Vector fAlpha;
        private Vector fSigma;

        /// <summary>
        /// Set alpha vector.
        /// </summary>
        public void SetAlpha(Vector alpha)
        {
            if (alpha == null)
            {
                fAlpha = null;
                return;
            }

            if (fAlpha == null)
                InitializeAlpha(alpha.Count);

            fAlpha.AssignConditional(VectorMath.Abs(alpha) >= CalcUtils.MinReversionRate, alpha, 0.0);
        }

        /// <summary>
        /// Set sigma vector.
        /// </summary>
        public void SetSigma(Vector sigma)
        {
            if (sigma == null)
            {
                fSigma = null;
                return;
            }

            if (fSigma == null)
                fSigma = Vector.Create(sigma.Count);

            fSigma.Assign(sigma);
        }

        /// <summary>
        /// Prepare cache for model.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            InitializeAlpha(factors.NumScenarios);
            InitializeSigma(factors.NumScenarios);
        }

        /// <summary>
        /// Get alpha at time t.
        /// </summary>
        public override void GetAlpha(Vector vout, double t)
        {
            vout.Assign(fAlpha);
        }

        /// <summary>
        /// Get sigma at time t for maturity time u.
        /// </summary>
        public override void GetSigma(Vector vout, double t, double u)
        {
            vout.Assign(fSigma);
        }

        private void InitializeAlpha(int scenarios)
        {
            fAlpha = Vector.Create(scenarios);
            fAlpha.Assign(CalcUtils.MinReversionRate);
        }

        private void InitializeSigma(int scenarios)
        {
            fSigma = Vector.Create(scenarios);
            fSigma.Assign(0.0);
        }
    }

    /// <summary>
    /// Price model to rebootstrap Hull-White 1-Factor Model parameters.
    /// </summary>
    [Serializable, DisplayName("Rebootstrapping Hull White 1 Factor Model Parameters")]
    [RebootstrappingModel]
    public sealed class RebootstrappingHullWhite1FactorModelParameters : HullWhite1FactorModelParametersModelBase
    {
        private readonly HullWhite1FactorModelParametersRebootstrapper fRebootstrapper;

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public RebootstrappingHullWhite1FactorModelParameters()
        {
            Time_Grid       = string.Empty;
            fRebootstrapper = new HullWhite1FactorModelParametersRebootstrapper();
        }

        /// <summary>
        /// Dates at which the parameters will be recalculated.
        /// </summary>
        /// <remarks>
        /// The sequence is extended to portfolio maturity by repeating the last interval. The scenario grid is used if this is left empty.
        /// </remarks>
        public string Time_Grid { get; set; }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (RebootstrappingHullWhite1FactorModelParameters)to;

            // Properties
            obj.Time_Grid = Time_Grid;
        }

        /// <inheritdoc/>
        public override void RegisterDependent(PriceFactorList factors)
        {
            base.RegisterDependent(factors);
            fRebootstrapper.RegisterDependent(factors, GetKey(), fID, fPriceFactor);
        }

        /// <summary>
        /// Clear any caches and prepare for calculation.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            fRebootstrapper.Prepare(factors, fPriceFactor, GetKey(), fID, Time_Grid, factors.NumScenarios);
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Alpha at horizon is cached.
        /// </remarks>
        public override void GetAlpha(Vector vout, double t)
        {
            if (t <= 0.0)
            {
                vout.Assign(fPriceFactor.GetAlpha());
                return;
            }

            // Calculate and store alpha and sigma at the scenario grid horizons that bracket t.
            fRebootstrapper.CacheModelParametersOnScenarioGrid(t);

            using (VectorScopedCache.Scope cache = Vector.CacheLike(vout))
            {
                Vector alpha = cache.Get();
                alpha.Assign(fRebootstrapper.AlphaCurve[t]);
                vout.AssignConditional(VectorMath.Abs(alpha) >= CalcUtils.MinReversionRate, alpha, 0.0);
            }
        }

        /// <inheritdoc/>
        /// <remarks>
        /// Sigma at horizon is cached.
        /// </remarks>
        public override void GetSigma(Vector vout, double t, double u)
        {
            double uMinusT = u - t;

            if (t <= 0.0)
            {
                vout.Assign(fPriceFactor.Sigma[uMinusT]);
                return;
            }

            // Calculate and store alpha and sigma at the scenario grid horizons that bracket t.
            fRebootstrapper.CacheModelParametersOnScenarioGrid(t);

            // Linear interpolation with flat extrapolation across sigma curve.
            fRebootstrapper.SigmaSurface[uMinusT][t].Get(vout);
        }

        /// <inheritdoc />
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            return false;
        }

        /// <summary>
        /// Rebootstrapper for Hull-White 1-Factor Model parameters.
        /// </summary>
        [Serializable]
        private sealed class HullWhite1FactorModelParametersRebootstrapper : RebootstrappingModelBase<HullWhite1FactorModelParameters>
        {
            /// <summary>
            /// Cache for Sigma VectorCurve across time grid.
            /// </summary>
            public VectorSurface SigmaSurface               { get; private set; }

            /// <summary>
            /// Cache for Alpha Vector across time grid.
            /// </summary>
            public VectorCurveFE AlphaCurve                 { get; private set; }

            /// <inheritdoc/>
            protected override void PrepareCache(int numScenarios)
            {
                AlphaCurve      = new VectorCurveFE(numScenarios, VectorType.Double);
                SigmaSurface    = new VectorSurface(2, typeof(VectorCurveFE), ExtrapolationMethod.Flat, numScenarios, VectorType.Double);
            }

            /// <inheritdoc/>
            protected override bool IsCachingRequired(double t)
            {
                return !SigmaSurface.X.Contains(t) || !AlphaCurve.X.Contains(t);
            }

            /// <inheritdoc/>
            protected override void CacheModelParametersAtBaseTime()
            {
                var fa = new[] { 0.0, 0.0 };
                var v = ScalarVector.Create(SigmaSurface.VectorSize, 0.0);
                for (int i = 0; i < fPriceFactor.Sigma.Count; ++i)
                {
                    fa[0] = fPriceFactor.Sigma.X[i];
                    v.Assign(fPriceFactor.Sigma.Y[i]);
                    SigmaSurface.SetValue(fa, v);
                }

                AlphaCurve.SetValue(0.0, fPriceFactor.Alpha);
            }

            /// <inheritdoc/>
            protected override void CacheModelParameters(Dictionary<string, object> results, double t)
            {
                var fa = new[] { 0.0, t };
                foreach (var kvp in results)
                {
                    switch (kvp.Key)
                    {
                        case "Sigma":
                            var curve = (VectorCurveFE)kvp.Value;
                            for (int i = 0; i < curve.Count; ++i)
                            {
                                fa[0] = curve.X[i];
                                SigmaSurface.SetValue(fa, curve.Y[i]);
                            }

                            break;
                        case "Alpha":
                            AlphaCurve.SetValue(t, (Vector)kvp.Value);
                            break;
                        default:
                            throw new AnalyticsException(
                                string.Format("{0} failed because it doesn't know how to handle changes to the property '{1}'.", fKey, kvp.Key));
                    }
                }
            }
        }
    }

    /// <summary>
    /// Rebootstrapper model base class.
    /// </summary>
    /// <typeparam name="TModelParameters">Model parameters price factor.</typeparam>
    [Serializable]
    public abstract class RebootstrappingModelBase<TModelParameters> where TModelParameters : IPriceFactor
    {
        [NonSerialized] protected string fKey;
        [NonSerialized] protected TModelParameters fPriceFactor;

        [NonSerialized] private string fFactorID;
        [NonSerialized] private PriceFactorList fPriceFactors;
        [NonSerialized] private MarketPrice fMarketData;
        [NonSerialized] private IRebootstrapper fRebootstrapper;
        [NonSerialized] private TimeGridIterator fDates;

        /// <inheritdoc/>
        public void RegisterDependent(PriceFactorList factors, string key, FactorID factorID, TModelParameters priceFactor)
        {
            IBootstrapper bootstrapper;
            MarketPrice marketPrice;
            GetBootstrapper(factors, priceFactor, factorID.ToCode(), out bootstrapper, out marketPrice);

            // Check if bootstrapper and market price are available if we are trying to bootstrap model parameters.
            if (marketPrice == null || bootstrapper == null)
                throw new AnalyticsException(string.Format("{0} failed because {1} is not being bootstrapped.", key, priceFactor.GetKey()));

            var rebootstrapper = bootstrapper as IRebootstrapper;
            if (rebootstrapper == null)
                throw new AnalyticsException(
                    string.Format(
                        "{0} failed because the bootstrapper configured for {1} does not support rebootstrapping.", key, priceFactor.GetKey()));

            bootstrapper.RegisterDependent(priceFactor.GetID(), marketPrice, factors, null);
        }

        /// <summary>
        /// Prepare for calculation.
        /// </summary>
        public void Prepare(PriceFactorList factors, TModelParameters priceFactor, string key, FactorID factorID, string timeGrid, int numScenarios)
        {
            fPriceFactors   = factors;
            fPriceFactor    = priceFactor;
            fKey            = key;
            fFactorID       = factorID.ToCode();

            IBootstrapper bootstrapper;
            GetBootstrapper(factors, priceFactor, fFactorID, out bootstrapper, out fMarketData);

            fRebootstrapper = (IRebootstrapper)bootstrapper;

            PrepareCache(numScenarios);

            var btg = new BaseTimeGrid("0d " + timeGrid, false, true);
            fDates = btg.Count >= 2
                ? new TimeGridIterator(factors.BaseDate, factors.EndDate, btg) : fPriceFactors.RiskFactors.ScenarioGrid;
        }

        /// <summary>
        /// Calculate and store model parameters at the scenario grid horizons that bracket t.
        /// </summary>
        public void CacheModelParametersOnScenarioGrid(double t)
        {
            double prev, next;
            FindBracketingDates(t, out prev, out next);
            CacheModelParametersAtHorizon(prev);
            CacheModelParametersAtHorizon(next);
        }

        /// <summary>
        /// Prepare cache before bootstrapping.
        /// </summary>
        protected abstract void PrepareCache(int numScenarios);

        /// <summary>
        /// Check if caching of model parameters is required.
        /// </summary>
        protected abstract bool IsCachingRequired(double t);

        /// <summary>
        /// Cache model parameters at time t = 0.
        /// </summary>
        protected abstract void CacheModelParametersAtBaseTime();

        /// <summary>
        /// Cache model parameters at time t.
        /// </summary>
        protected abstract void CacheModelParameters(Dictionary<string, object> results, double t);

        /// <summary>
        /// Cache model parameters rebootstrapped at time t.
        /// </summary>
        private void CacheModelParametersAtHorizon(double t)
        {
            Debug.Assert(t >= 0.0);

            if (!IsCachingRequired(t))
                return;

            if (CalcUtils.IsTiny(t))
            {
                // Copy model parameters from price factor.
                CacheModelParametersAtBaseTime();
            }
            else
            {
                // Rebootstrap.
                var errors = new ErrorList();
                var results = new Dictionary<string, object>();

                if (!fRebootstrapper.Calculate(fMarketData, fPriceFactors, null, t, results, errors))
                {
                    // Silently do nothing if rebootstrapping of parameters is not successful.
                    return;
                }

                // Calculate and cache model paramters.
                CacheModelParameters(results, t);
            }
        }

        /// <summary>
        /// Get the boostrapper and the market price.
        /// </summary>
        private void GetBootstrapper(PriceFactorList factors, TModelParameters priceFactor, string factorID, out IBootstrapper bootstrapper, out MarketPrice marketPrice)
        {
            marketPrice = null;
            bootstrapper = null;

            var marketDataFactor =
                factors.MarketPrices.FirstOrDefault(
                    s =>
                        s.Bootstrapper.PriceFactorType == priceFactor.GetType() &&
                        s.MarketPrice.ID.ID == factorID);

            if (marketDataFactor != null && marketDataFactor.Bootstrapper != null && marketDataFactor.MarketPrice != null)
            {
                marketPrice = marketDataFactor.MarketPrice;
                bootstrapper = marketDataFactor.Bootstrapper;
            }
        }

        /// <summary>
        /// Set prev to the largest scenario grid date less than or equal to t, or zero if there is no such date.
        /// Set next to the smallest scenario grid date greater than or equal to t, or the last scenario grid date if there is no such date.
        /// </summary>
        /// <remarks>
        /// We assume that the scenario grid to contain at least one point, and its first point to be zero.
        /// </remarks>
        private void FindBracketingDates(double t, out double prev, out double next)
        {
            prev = 0.0;
            next = 0.0;
            var tgi = fDates;
            tgi.Reset();
            for (int j = 0; tgi.Next(); ++j)
            {
                next = tgi.T;
                if (next > t)
                    break;
                prev = tgi.T;
                if (next >= t)
                    break;
            }
        }
    }
}