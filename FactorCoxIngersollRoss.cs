/// <author>
/// Nathalie Rouille
/// </author>
/// <owner>
/// Nathalie Rouille
/// </owner>
/// <summary>
/// Risk Factors and Price models for the Cox-Ingersoll-Ross model for interest rate.
/// </summary>
using System;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// A CIR process that is specialized to interest rate.
    /// </summary>
    [Serializable]
    public class InterestRateCIRProcess : CIRProcess
    {
    }

    /// <summary>
    /// CIRInterestRateModel class.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Cox-Ingersoll-Ross Interest Rate Model")]
    public class CIRInterestRateModel : InterestRateModel
    {
        protected double fTheta = 0.0;
        protected double fKappa = 0.0;
        protected double fSigma = 0.0;
        protected double fLambda = 0.0;
        [NonSerialized]
        protected InterestRateCIRProcess fProcess = null;

        // Cached value incorporating the market price of risk
        // These need to be serialized as they are only calculated when Theta or Kappa or Sigma or Lambda is set
        private double fLongRunLevel       = 0.0;
        private double fMeanReversionSpeed = 0.0;

        /// <summary>
        /// Default constructor.
        /// </summary>
        public CIRInterestRateModel()
        {
            Use_Deterministic_Shift = YesNo.No;
        }

        public double Reversion_Level
        {
            get { return fTheta;  } set { fTheta = value; ComputeMeanLevelAndReversionSpeed();  }
        }

        public double Reversion_Speed
        {
            get { return fKappa;  } set { fKappa = value; ComputeMeanLevelAndReversionSpeed();  }
        }

        public double Vol
        {
            get { return fSigma;  } set { fSigma = value; ComputeMeanLevelAndReversionSpeed();  }
        }

        public double Risk_Premium
        {
            get { return fLambda; } set { fLambda = value; ComputeMeanLevelAndReversionSpeed(); }
        }

        public YesNo Use_Deterministic_Shift
        {
            get; set;
        }

        public double Initial_Process_Value
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (CIRInterestRateModel)to;

            // Properties
            obj.Reversion_Level = this.Reversion_Level;
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Vol = this.Vol;
            obj.Risk_Premium = this.Risk_Premium;
            obj.Use_Deterministic_Shift = this.Use_Deterministic_Shift;
            obj.Initial_Process_Value = this.Initial_Process_Value;

            // Fields
        }

        /// <summary>
        /// Closed form solution for a discount factor in CIR model.
        /// </summary>
        /// <remarks>
        /// In order to avoid expressions of the form double.PositiveInfinity / double.PositiveInfinity we have divided some numerators and denominators by common factors.
        /// </remarks>
        public void DiscountFactorValue(Vector vout, double t, double u, double meanReversionSpeed, double longRunLevel, double sigma, Vector shortRateValue)
        {
            double dt = u - t;
            double sigmaSqr = sigma * sigma;
            double h = Math.Sqrt(meanReversionSpeed * meanReversionSpeed + 2.0 * sigmaSqr);
            double psi = meanReversionSpeed + h;

            // (1) Gamma would typically be exp(h * dt) - 1, but we scale it by exp(-h * dt)
            double gamma = 1.0 - Math.Exp(-h * dt);

            // (2) Similarly we scale the denominator by exp(-h * dt) (by scaling both we are effectively multiplying by 1)
            double overDenominator = 1.0 / (2.0 * h * Math.Exp(-h * dt) + psi * gamma);

            double logA = 2.0 * meanReversionSpeed * longRunLevel / sigmaSqr * (Math.Log(2.0 * h * overDenominator) + 0.5 * (meanReversionSpeed - h) * dt);
            double B = 2.0 * (gamma) * overDenominator;
            vout.Assign(logA - B * shortRateValue);

            if (Use_Deterministic_Shift == YesNo.Yes)
            {
                // (3) We perform a similar scaling here as well.
                double gammat = 1.0 - Math.Exp(-h * t) ;
                double gammau = 1.0 - Math.Exp(-h * u);
                double overDenominatort = 1.0 / (2.0 * h * Math.Exp(-h * t) + psi * gammat);
                double overDenominatoru = 1.0 / (2.0 * h * Math.Exp(-h * u) + psi * gammau);
                double initialProcessValue = GetInitialProcessValue();
                var curve = fPriceFactor.GetVectorCurve();
                vout.Add(curve[t] * t - curve[u] * u + 2.0 * meanReversionSpeed * longRunLevel / sigmaSqr * (Math.Log(overDenominatort / overDenominatoru) + h * dt - 0.5 * psi * dt) + 2.0 * initialProcessValue * (gammau * overDenominatoru - gammat * overDenominatort));
            }

            vout.Assign(VectorMath.Exp(vout));
        }

        /// <summary>
        /// Get or calculate initial process value.
        /// </summary>
        public double GetInitialProcessValue()
        {
            // If Initial_Process_Value is specified then use it.
            // Validation ensures Initial_Process_Value > 0 when Use_Deterministic_Shift is Yes (CIR++).
            if (Initial_Process_Value > 0.0)
                return Initial_Process_Value;

            using (var cache = Vector.Cache(VectorCurveHelpers.TargetVectorSize(fPriceFactor)))
            {
                // Calculate estimate of r(0)
                Vector initialRate = cache.Get();
                ComputeInitialShortRate(initialRate);

                // If estimate not positive then use Reversion_Level (validation ensures Reversion_Level > 0)
                Vector initialProcessValue = cache.Get();
                initialProcessValue.AssignConditional(initialRate > 0.0, initialRate, Reversion_Level);
                return initialProcessValue[0];
            }
        }

        /// <summary>
        /// Returns the short rate value at time 0 from the price factor curve.
        /// </summary>
        public void ComputeInitialShortRate(Vector shortRate)
        {
            shortRate.Clear();

            if (fPriceFactor != null)
            {
                var curve = fPriceFactor.GetVectorCurve();
                if (curve.Count >= 2)
                {
                    shortRate.Assign((curve.Y[1] * curve.X[1] - curve.Y[0] * curve.X[0]) / (curve.X[1] - curve.X[0]));
                }
                else if (curve.Count >= 1)
                {
                    shortRate.Assign(curve.Y[0]);
                }
            }
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess                      = riskFactors.Register<InterestRateCIRProcess>(fID);
            fProcess.Reversion_Level      = fLongRunLevel;
            fProcess.Reversion_Speed      = fMeanReversionSpeed;
            fProcess.Vol                  = Vol;
            fProcess.Initial_Value        = GetInitialProcessValue();
        }

        /// <summary>
        /// Use the default deflator.
        /// </summary>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            TimeGridDeflation(vout, t, u, fProcess.Path().X);
        }

        /// <summary>
        /// Discount factor at time for maturity time u.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (t <= 0.0)
            {
                vout.Assign(VectorMath.Exp(fPriceFactor.GetVectorCurve()[u] * -u));
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector process = cache.Get();
                fProcess.Path().GetValue(process, t);
                DiscountFactorValue(vout, t, u, fMeanReversionSpeed, fLongRunLevel, fSigma, process);
            }
        }

        /// <summary>
        /// Validate deal parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);
            ComputeMeanLevelAndReversionSpeed();

            if (fMeanReversionSpeed <= CalcUtils.MinReversionRate)
                errors.Add(ErrorLevel.Error, "Invalid parameters for " + GetType().Name + "." + fID.ToCode() + ", Reversion_Speed + Vol * Risk_Premium must be greater than " + CalcUtils.MinReversionRate);

            if (Reversion_Level <= 0.0)
                errors.Add(ErrorLevel.Error, "Invalid parameters for " + GetType().Name + "." + fID.ToCode() + ", Reversion_Level must be positive");

            if (fMeanReversionSpeed > CalcUtils.MinReversionRate && Reversion_Level > 0.0 && 2.0 * Reversion_Speed * Reversion_Level <= Vol * Vol)
                errors.Add(ErrorLevel.Warning, "Model parameters for " + GetType().Name + "." + fID.ToCode() + " do not satisfy Feller condition: 2 * Reversion_Speed * Reversion_Level > Vol * Vol");

            if (Use_Deterministic_Shift == YesNo.Yes && Initial_Process_Value <= 0.0)
                errors.Add(ErrorLevel.Error, "Invalid parameters for " + GetType().Name + "." + fID.ToCode() + ", Initial_Process_Value must be positive when Use_Deterministic_Shift is Yes");
            else if (Use_Deterministic_Shift == YesNo.No && Initial_Process_Value < 0.0)
                errors.Add(ErrorLevel.Error, "Invalid parameters for " + GetType().Name + "." + fID.ToCode() + ", Initial_Process_Value must be positive or zero");
        }

        /// <summary>
        /// Compute the mean reversion speed and long run mean taking into account the market price of risk.
        /// </summary>
        protected void ComputeMeanLevelAndReversionSpeed()
        {
            fMeanReversionSpeed = Reversion_Speed + Vol * Risk_Premium;
            fLongRunLevel = (fMeanReversionSpeed > 0.0 ? Reversion_Speed * Reversion_Level / fMeanReversionSpeed : Reversion_Level);
        }
    }
}