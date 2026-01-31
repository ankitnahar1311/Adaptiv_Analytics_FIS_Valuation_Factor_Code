/// <author>
/// Alastair Wilkins
/// </author>
/// <owner>
/// Alastair Wilkins
/// </owner>
/// <summary>
/// Price factor and price factor model for LGM valuation model.
/// </summary>
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Static functions for LGM model parameters.
    /// </summary>
    public static class LGMModelParameters
    {
        /// <summary>
        /// Return b[t] if curve not empty, otherwise set b(t) = (1 - exp(-alpha * t) / alpha.
        /// </summary>
        public static double GetB(double t, DoubleCurveGeneral b, double alpha)
        {
            if (b == null || b.Count == 0)
            {
                if (Math.Abs(alpha) > CalcUtils.MinReversionRate)
                    return (1.0 - Math.Exp(-alpha * t)) / alpha;
                
                return t;
            }

            return b[t];
        }
    }

    /// <summary>
    /// Base class of price factor models for the LGM parameters price factor.
    /// </summary>
    [Serializable]
    public abstract class LinearGaussMarkovModel : GenericModel<LinearGaussMarkovFactor>
    {
        /// <summary>
        /// Get value on variance curve at time t for maturity time u.
        /// </summary>
        public abstract void GetZeta(Vector zeta, double t, double u);

        /// <summary>
        /// Get value on mean reversion curve at time t for maturity time u.
        /// </summary>
        public abstract void GetB(Vector b, double t, double u);
    }

    /// <summary>
    /// Price factor for valuation models that need LGM parameters.
    /// Stores the LGM model parameters.
    /// </summary>
    [Serializable]
    public class LinearGaussMarkovFactor : GenericPriceFactor<LinearGaussMarkovModel>
    {
        private readonly DoubleCurveGeneral fZeta  = new DoubleCurveGeneral();
        private readonly DoubleCurveGeneral fB     = new DoubleCurveGeneral(); 

        /// <summary>
        /// Variance curve.
        /// </summary>
        public DoubleCurveGeneral Zeta
        {
            get { return fZeta;     } set { fZeta.Assign(value); }
        }

        /// <summary>
        /// Curve that controls mean reversion.
        /// </summary>
        public DoubleCurveGeneral B
        {
            get { return fB;     } set { fB.Assign(value); }
        }

        /// <summary>
        /// Mean reversion rate used when B curve is empty.
        /// </summary>
        public double Alpha
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (LinearGaussMarkovFactor)to;

            // Properties
            obj.Zeta    = Zeta;
            obj.B       = B;
            obj.Alpha   = Alpha;

            // Fields
        }

        /// <summary>
        /// Validate model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            if (!CalcUtils.IsTiny(Alpha) && fB.Count > 0)
                errors.Add(ErrorLevel.Warning, "Alpha ignored when B curve is not empty.");
        }

        /// <summary>
        /// Get value on variance curve at time t for maturity time u.
        /// </summary>
        public void GetZeta(Vector zeta, double t, double u)
        {
            if (fModel != null)
            {
                fModel.GetZeta(zeta, t + fParent.fTimeShift, u + fParent.fTimeShift);
            }
            else
            {
                // Risk neutral is the same as constant.
                zeta.Assign(fZeta[u - t]);
            }
        }

        /// <summary>
        /// Get value on mean reversion curve at time t for maturity time u.
        /// </summary>
        public void GetB(Vector b, double t, double u)
        {
            if (fModel != null)
            {
                fModel.GetB(b, t + fParent.fTimeShift, u + fParent.fTimeShift);
            }
            else
            {
                // Risk neutral is the same as constant.
                b.Assign(LGMModelParameters.GetB(u - t, fB, Alpha));
            }
        }

        /// <summary>
        /// Returns the IDs identifying the scalars inside the associated price factor
        /// Any segments are comma separated, e.g. "InterestRate.USD,0.5".
        /// The IDs should include the coordinates of the points so that interpolation etc
        /// can be done on them.
        /// </summary>
        public override string[] GetPointIDs()
        {
            return DeterministicModelUtils.GetPointIDs(Zeta);
        }

        /// <summary>
        /// Returns values for the numbers in this price factor that would make GetValue(0)
        /// give the same value as GetValue(t) does with the current price model.
        /// The number and order of the values must correspond to the output of GetPointIDs.
        /// </summary>
        public override Vector[] PointValues(Func<Vector> alloc, double t)
        {
            DoubleCurve curve = Zeta;
            Vector[] values = new Vector[curve.Count];
            for (int i = 0; i < curve.Count; ++i)
            {
                double period = curve.X[i];
                Vector v = alloc();
                GetZeta(v, t, t + period);
                values[i] = v;
            }

            return values;
        }

        /// <inheritdoc />
        public override double[] GetPointValues()
        {
            return Zeta.Y.Select(v => (double)v).ToArray();
        }

        /// <summary>
        /// Fix any decrease in the variance (Zeta) curve.
        /// </summary>
        public override void FixUpState(FixupStateLogger logger)
        {
            base.FixUpState(logger);

            // Ensure that Zeta curve is zero at time zero
            Zeta[0.0] = 0.0;

            // Ensure that Zeta curve is increasing
            var y = Zeta.Y;
            for (int i = 1; i < y.Count; ++i)
            {
                if (y[i] < y[i - 1])
                {
                    string message = string.Format(CultureInfo.InvariantCulture, "Fixing decrease in {0} Zeta curve between time {1} and time {2}", GetKey(), Zeta.X[i - 1], Zeta.X[i]);
                    logger.Add(ErrorLevel.Info, message);
                    y[i] = y[i - 1];
                }
            }
        }
    }

    /// <summary>
    /// Price factor model for the LGM parameters price factor that uses the bootstrapper
    /// configured for the price factor to recalculate the parameters for each scenario and horizon.
    /// </summary>
    /// <remarks>
    /// This doesn't yet handle bootstrappers that vary with time Alpha or B as well as Zeta.
    /// </remarks>
    [Serializable]
    [RebootstrappingModel]
    public class RebootstrappingLinearGaussMarkovModel : LinearGaussMarkovModel
    {
        private readonly LinearGaussMarkovFactorRebootstrapper fRebootstrapper;

        /// <summary>
        /// Initializes a new instance of the class.
        /// </summary>
        public RebootstrappingLinearGaussMarkovModel()
        {
            Time_Grid       = string.Empty;
            fRebootstrapper = new LinearGaussMarkovFactorRebootstrapper();
        }

        /// <summary>
        /// Dates at which the LGM parameters will be recalculated.
        /// </summary>
        /// <remarks>
        /// The sequence is extended to portfolio maturity by repeating the last interval. The scenario grid is used if this is left empty.
        /// </remarks>
        public string Time_Grid { get; set; }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (RebootstrappingLinearGaussMarkovModel)to;

            // Properties
            obj.Time_Grid = Time_Grid;
        }

        public override void RegisterDependent(PriceFactorList factors)
        {
            base.Prepare(factors);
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
        
        /// <summary>
        /// Get value on variance curve at time t for maturity time u.
        /// </summary>
        public override void GetZeta(Vector vout, double t, double u)
        {
            double uMinusT = u - t;

            if (t <= 0.0)
            {
                vout.Assign(fPriceFactor.Zeta[uMinusT]);
                return;
            }

            // Calculate and store zetas at the scenario grid horizons that bracket t.
            fRebootstrapper.CacheModelParametersOnScenarioGrid(t);

            // Interpolate linearly on horizon.
            fRebootstrapper.ZetaSurface[uMinusT][t].Get(vout);
        }

        /// <summary>
        /// Get value on mean reversion curve at time t for maturity time u.
        /// </summary>
        public override void GetB(Vector b, double t, double u)
        {
            b.Assign(fPriceFactor.B[u - t]);
            b.MultiplyBy(1.0 + u - t);
        }

        /// <summary>
        /// Rebootstrapper for Linear Gauss Markov Model parameters.
        /// </summary>
        [Serializable]
        private sealed class LinearGaussMarkovFactorRebootstrapper : RebootstrappingModelBase<LinearGaussMarkovFactor>
        {
            /// <summary>
            /// Evolution of zeta curve over time.
            /// </summary>
            public VectorSurface ZetaSurface { get; private set; }

            /// <inheritdoc/>
            protected override void PrepareCache(int numScenarios)
            {
                ZetaSurface = new VectorSurface(2, typeof(VectorCurveGeneral), ExtrapolationMethod.Flat, numScenarios);
            }

            /// <inheritdoc/>
            protected override bool IsCachingRequired(double t)
            {
                return !ZetaSurface.X.Contains(t);
            }

            /// <inheritdoc/>
            protected override void CacheModelParametersAtBaseTime()
            {
                var fa = new[] { 0.0, 0.0 };
                var v = ScalarVector.Create(ZetaSurface.VectorSize, 0.0);
                for (int i = 0; i < fPriceFactor.Zeta.Count; ++i)
                {
                    fa[0] = fPriceFactor.Zeta.X[i];
                    v.Assign(fPriceFactor.Zeta.Y[i]);
                    ZetaSurface.SetValue(fa, v);
                }
            }

            /// <inheritdoc/>
            protected override void CacheModelParameters(Dictionary<string, object> results, double t)
            {
                var fa = new[] { 0.0, t };
                foreach (var kvp in results)
                {
                    switch (kvp.Key)
                    {
                        case "Zeta":
                            var curve = (VectorCurveGeneral)kvp.Value;
                            for (int i = 0; i < curve.Count; ++i)
                            {
                                fa[0] = curve.X[i];
                                ZetaSurface.SetValue(fa, curve.Y[i]);
                            }

                            break;
                        case "Alpha":
                        case "B":
                            throw new AnalyticsException(
                                string.Format("{0} failed because it does not support bootstrappers that vary Alpha or B as well as Zeta.", fKey));
                        default:
                            throw new AnalyticsException(
                                string.Format("{0} failed because it doesn't know how to handle changes to the property '{1}'.", fKey, kvp.Key));
                    }
                }
            }
        }
    }
}