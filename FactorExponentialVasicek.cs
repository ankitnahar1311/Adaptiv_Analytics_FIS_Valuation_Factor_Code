/// <author>
/// Alastair Wilkins, Nathalie Antunes
/// </author>
/// <owner>
/// Nathalie Antunes
/// </owner>
/// <summary>
/// Price model for the Exponential Vasicek Hazard Rate model
/// hazard rate is modelled as a log normal process, more precisely
///  the log of the hazard rate is a mean reverting process.
///
///  Price model attaches an OrnsteinUhlenbeck Process.
/// </summary>
using System;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Class ExpVasicekHazardRateModel.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Exponential Vasicek Hazard Rate Model")]
    public class ExpVasicekHazardRateModel : SurvivalProbModel
    {
        [NonSerialized]
        public OrnsteinUhlenbeckProcess fProcess = null;

        protected const int MinPeriodsInYear = 20; // Minimum number of periods in year for numerical integration

        protected double fSigma = 0.0; // Volatility of underlying Vasicek model
        protected double fAlpha = 1.0; // Reversion rate of underlying Vasicek model
        protected double fTheta = 0.0; // Long-time limit of expectation of log of default intensity
        protected double fInitValue = 1.0; // Initial value of default intensity (treated as model parameter). If not specified, set to equilibrium value.
        protected double fLogInitValue = 0.0; // Logarithm of initial value of default intensity
        protected RateCurve fLnDefaultIntensity = new RateCurve(); // Log of the hazard rate curve ln(h(t)) for each outer time scenario t

        public double Alpha
        {
            get { return fAlpha; } set { SetAlpha(value); }
        }

        public double Sigma
        {
            get { return fSigma; } set { SetSigma(value); }
        }

        public double Theta
        {
            get { return fTheta; } set { fTheta = value; }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (ExpVasicekHazardRateModel)to;

            // Properties
            obj.Alpha = this.Alpha;
            obj.Sigma = this.Sigma;
            obj.Theta = this.Theta;

            // Fields
            obj.fInitValue = this.fInitValue;
            obj.fLogInitValue = this.fLogInitValue;
            obj.fLnDefaultIntensity = this.fLnDefaultIntensity;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess = riskFactors.Register<OrnsteinUhlenbeckProcess>(fID);
            fProcess.Reversion_Speed = fAlpha;
        }

        /// <summary>
        /// Get vector of survival probability at time t for maturity time u.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0.0)
            {
                vout.Assign(VectorMath.Exp(-fPriceFactor.GetVectorCurve()[u]));
                return;
            }

            if (t == u)
            {
                vout.Assign(1.0);
                return;
            }

            int numberOfPeriods = (int)Math.Floor(MinPeriodsInYear * (u - t));
            if (numberOfPeriods < 1)
            {
                // Average on the edge only for 1 period
                numberOfPeriods = 1;
            }

            double dt             = (u - t) / numberOfPeriods;
            double factorIntegral = (u - t) / (numberOfPeriods + 1);
            double beta           = fSigma * fSigma / (4.0 * fAlpha);
            double expTimet        = Math.Exp(-fAlpha * t);

            using (var cache = Vector.CacheLike(vout))
            {
                // Calculate the log of the default intensity at t; note a change from the scalar version,
                // in that we interpolate the process value rather than interpolating log intensities
                // computed at known process values.
                Vector lnDefaultIntensity   = cache.Get(fLogInitValue * expTimet + fTheta * (1.0 - expTimet) + fSigma * fProcess.Path()[t]);
                Vector mi                   = cache.Get();
                Vector expect               = cache.Get();
                Vector integralExpect       = cache.GetClear(); // int_t^u E(h(s)|F_t) ds
                Vector doubleIntegralExpect = cache.GetClear(); // int_[t,u]^2 E(h(s)h(v)|F_t) ds dv

                for (int i = 1; i <= numberOfPeriods; ++i)
                {
                    double expTimei = Math.Exp(-fAlpha * i * dt);
                    mi.Assign(lnDefaultIntensity * expTimei + fTheta * (1.0 - expTimei));
                    double vol = beta * (1.0 - expTimei * expTimei);

                    expect.Assign(VectorMath.Exp(mi + vol));
                    integralExpect.Add(expect);

                    doubleIntegralExpect.Add(VectorMath.Exp(2.0 * mi + 4.0 * vol));

                    for (int j = 1; j < i; ++j)
                    {
                        double expTimej = Math.Exp(-fAlpha * j * dt);
                        doubleIntegralExpect.Add(2.0 * expect * VectorMath.Exp(lnDefaultIntensity * expTimej + fTheta * (1.0 - expTimej) + beta * (1.0 - expTimej * expTimej + 2.0 * (expTimei / expTimej - expTimei * expTimej))));
                    }
                }

                Vector ht = cache.Get(VectorMath.Exp(lnDefaultIntensity));

                // add the left edges of the integration domain (i=0 and j=0) and average
                doubleIntegralExpect.Assign(CalcUtils.Sqr(factorIntegral) * (doubleIntegralExpect + ht * ht + 2.0 * ht * integralExpect));
                integralExpect.Assign(factorIntegral * (integralExpect + ht));

                // Approximate the survival probability by considering the integral of the hazard rate as a normal variable.
                // Cap probability at 1; the numerical integration is approximate and can occasionally produce probabilities
                // greater than 1.
                vout.Assign(VectorMath.Min(1.0, VectorMath.Exp(-integralExpect + 0.5 * (doubleIntegralExpect - integralExpect * integralExpect))));
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Prepare to update curves, and set initial default intensity.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            // Determine the initial default intensity and its logarithm.
            VectorCurve originalCurve = fPriceFactor.GetVectorCurve();
            if ((originalCurve.Count > 1) && (originalCurve.X[1] > originalCurve.X[0]))
            {
                // If a Survival Probability curve has been supplied,
                // then the initial hazard rate is obtained by differentiation.
                fInitValue = (originalCurve.Y[1][0] - originalCurve.Y[0][0]) / (originalCurve.X[1] - originalCurve.X[0]);
                fLogInitValue = Math.Log(fInitValue);
            }
            else
            {
                // If no curve has been supplied, the default intensity is initially given its equilibrium value
                fLogInitValue = fTheta;
                fInitValue = Math.Exp(fTheta);
            }
        }

        /// <summary>
        /// Alpha property write method.
        /// </summary>
        protected void SetAlpha(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0.0, string.Format("Attempt to set negative Alpha for {0} {1}.", fID, Property.DisplayName(GetType())));

            fAlpha = Math.Max(value, CalcUtils.MinReversionRate);

            // Also set the reversion speed for the underlying process
            if (fProcess != null)
            {
                fProcess.Reversion_Speed = fAlpha;
            }
        }

        /// <summary>
        /// Sigma property write method.
        /// </summary>
        protected void SetSigma(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0.0, string.Format("Attempt to set negative Sigma for {0} {1}.", fID, Property.DisplayName(GetType())));

            fSigma = Math.Max(value, 0.0);
        }
    }
}