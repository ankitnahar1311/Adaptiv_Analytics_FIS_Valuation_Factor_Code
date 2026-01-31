/// <author>
/// Nick Lea, Hugh Luckock, Alastair Wilkins
/// </author>
/// <owner>
/// Alastair Wilkins
/// </owner>
/// <summary>
/// Risk Factors and Price models for the Hull-White model.
/// </summary>
using System;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// OrnsteinUhlenbeckProcess for Hull-White interest rate and hazard rate models.
    /// </summary>
    [Serializable]
    public class HullWhiteProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// Hull-White hazard rate model
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Hull White Hazard Rate Model")]
    public class HWHazardRateModel : SurvivalProbModel
    {
        [NonSerialized]
        public HullWhiteProcess fProcess = null;

        protected double fSigma = 0.0;
        protected double fAlpha = 0.0;

        /// <summary>
        /// Constant short term hazard rate mean reversion speed.
        /// </summary>
        public double Alpha
        {
            get { return fAlpha; } set { SetAlpha(value); }
        }

        /// <summary>
        /// Constant short term hazard rate volatility.
        /// </summary>
        public double Sigma
        {
            get { return fSigma; } set { SetSigma(value); }
        }

        /// <summary>
        /// Constant market price of risk.
        /// </summary>
        public double Lambda
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (HWHazardRateModel)to;

            // Properties
            obj.Alpha = this.Alpha;
            obj.Sigma = this.Sigma;
            obj.Lambda = this.Lambda;

            // Fields
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess = riskFactors.Register<HullWhiteProcess>(fID);
            fProcess.Reversion_Speed = fAlpha;
        }

        /// <summary>
        /// Survival probability at time t for maturity time u.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0.0)
            {
                vout.Assign(VectorMath.Exp(-fPriceFactor.GetVectorCurve()[u]));
            }
            else
            {
                double btu, b0t, k; // b denotes the "B" function in Hull White model; has unit of time.

                if (fAlpha == 0)
                {
                    btu = u - t;
                    b0t = t;
                    k = u * t;
                }
                else
                {
                    double expAlphat = Math.Exp(-fAlpha * t);
                    btu = (1 - Math.Exp(-fAlpha * (u - t))) / fAlpha;
                    b0t = (1 - expAlphat) / fAlpha;
                    k = 0.5 * btu * (1 - expAlphat * expAlphat) / fAlpha + (b0t * b0t);
                }

                using (var cache = Vector.CacheLike(vout))
                {
                    var curve = fPriceFactor.GetVectorCurve();
                    Vector rateDiff = cache.Get(curve[t] - curve[u]);
                    Vector k2 = cache.Get(fSigma * btu);
                    Vector k3 = cache.Get(rateDiff - (0.5 * fSigma * k + Lambda * b0t) * k2);

                    // Interpolate the state curves at t
                    fProcess.Path().GetValue(vout, t);

                    VectorEngine.Current.Maths.HullWhite(vout, vout, k2, k3);
                }
            }
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Set mean reversion speed parameter.
        /// </summary>
        protected void SetAlpha(double value)
        {
            if (Math.Abs(value) >= CalcUtils.MinReversionRate)
            {
                fAlpha = value;
            }
            else
            {
                fAlpha = 0.0;
            }

            if (fProcess != null) 
            { 
                fProcess.Reversion_Speed = fAlpha; // Also set the risk factor parameter
            } 
        }

        /// <summary>
        /// Set volatility parameter.
        /// </summary>
        protected void SetSigma(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0.0, string.Format("Attempt to set negative Sigma for {0} {1}.", fID, Property.DisplayName(GetType())));

            fSigma = Math.Max(value, 0.0);
        }
    }
}