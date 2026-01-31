/// <author>
/// Philip Koop
/// </author>
/// <owner>
/// Philip Koop
/// </owner>
/// <summary>
/// 1-factor mean-reverting models for forward prices and forward spreads.
/// </summary>
using System;
using System.Collections.Generic;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// An Ornstein-Uhlenbeck process specialized for identification.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Ornstein Uhlenbeck Forward Price Process")]
    public class ClewlowStricklandProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// An Ornstein-Uhlenbeck process specialized for identification.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Ornstein Uhlenbeck Forward Spread Process")]
    public class ForwardSpreadProcess : OrnsteinUhlenbeckProcess
    {
    }

    /// <summary>
    /// A 1-factor geometric mean-reverting model of forward prices.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Clewlow Strickland Forward Price Model")]
    public class CSForwardPriceModel : ForwardPriceModel
    {
        [NonSerialized]
        public ClewlowStricklandProcess fProcess = null;

        protected double fSigma = 0;
        protected double fAlpha = 0;

        /// <summary>
        /// The model volatility parameter.
        /// </summary>
        public double Sigma
        {
            get { return fSigma; } set { SetSigma(value); }
        }

        /// <summary>
        /// The model mean-reversion speed parameter.
        /// </summary>
        public double Alpha
        {
            get { return fAlpha; } set { SetAlpha(value); }
        }

        /// <summary>
        /// The model drift parameter.
        /// </summary>
        public double Drift { get; set; }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (CSForwardPriceModel)to;

            // Properties
            obj.Sigma = this.Sigma;
            obj.Alpha = this.Alpha;
            obj.Drift = this.Drift;

            // Fields
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        /// <remarks>
        /// Base implementation does nothing.
        /// When registering Risk Factors, if the Risk Factor has a one to one match with the a Correlated Normal, 
        /// you can allow the framework to Generate the paths for the RiskFactor by using riskFactors.Register(). 
        /// If there is not a one to one match, you should use riskFactors.RegisterCorrelatedNormal and riskFactors.RegisterFactor, 
        /// storing references to the Correlated Normals and Risk Factors (and whether or not the Risk Factors already existed), 
        /// and then generate the paths in the GeneratePaths method for any Risk Factors which did not already exist.
        /// </remarks>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess = riskFactors.Register<ClewlowStricklandProcess>(fID);
            fProcess.Reversion_Speed = fAlpha;
        }
        
        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Get forward price as of time <paramref name="t"/> for delivery <paramref name="priceDate"/> bypassing data cache.
        /// </summary>
        /// <param name="priceDate">Delivery time.</param>
        /// <remarks>
        /// Note that priceDate is a date, but t is a year fraction relative to the simulation base date.
        /// </remarks>
        protected override void CalculateValue(Vector vout, double t, TDate priceDate)
        {
            vout.Assign(fPriceFactor.Curve[priceDate]);

            if (t > 0.0)
            {
                double priceTime = CalcUtils.DaysToYears(fPriceFactor.Curve.GetNextPoint(priceDate) - fPriceFactor.fParent.BaseDate);
                double sigmaExp = fSigma;
                if (t > priceTime)
                {
                    // if historical prices are requested, simulate only up to the date they were fixed
                    t = priceTime;
                }
                else
                {
                    sigmaExp *= Math.Exp(fAlpha * (t - priceTime));
                }

                using (var cache = Vector.CacheLike(vout))
                {
                    Vector vol = cache.Get();
                    fProcess.DriverVol(vol, t);
                    vol.MultiplyBy(sigmaExp);
                    Vector value = cache.Get();
                    fProcess.Path().GetValue(value, t);
                    vout.MultiplyBy(VectorMath.Exp(Drift * t - 0.5 * vol * vol + sigmaExp * value));
                }
            }
        }

        /// <summary>
        /// Set the model volatility parameter, coercing to be non-negative.
        /// </summary>
        private void SetSigma(double value)
        {
            System.Diagnostics.Debug.Assert(value >= 0, string.Format("Attempt to set negative Sigma for {0} {1}.", fID, Property.DisplayName(GetType())));

            fSigma = Math.Max(value, 0);
        }

        /// <summary>
        /// Set the model mean-reversion parameter, coercing small magnitudes to be zero.
        /// </summary>
        private void SetAlpha(double value)
        {
            if (Math.Abs(value) >= CalcUtils.MinReversionRate)
                fAlpha = value;
            else
                fAlpha = 0.0;

            // Also set the risk factor parameter
            if (fProcess != null)
               fProcess.Reversion_Speed = fAlpha;
        }
    }

    /// <summary>
    /// A 1-factor arithmetic mean-reverting model of forward spreads.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Ornstein Uhlenbeck Forward Spread Model")]
    public class OUForwardSpreadModel : ForwardPriceModel
    {
        [NonSerialized]
        protected ForwardSpreadProcess fProcess = null;
        protected PriceCurve fVol = new PriceCurve();
        protected PriceCurve fRevLevel = new PriceCurve();
        protected double fRevSpeed = 0.0;
        protected double fLastT = 0.0;
        protected double fLastExpAt = 1.0; // exp(-alpha.t) cached to save time on consecutive calls with same t value
        protected bool fVolIsConstant = false;
        protected PriceCurve fSpotVolsByTime = null;
        protected double fOffset = 0.0;

        /// <summary>
        /// The model volatility parameter.
        /// </summary>
        [DisplayProperties("Date,Value")]
        public PriceCurve Volatility
        {
            get { return fVol;        } set { fVol.Assign(value);         }
        }

        /// <summary>
        /// The model mean-reversion speed parameter.
        /// </summary>
        public double Reversion_Speed
        {
            get { return fRevSpeed;   } set { SetReversionSpeed(value);   }
        }

        /// <summary>
        /// The model mean-reversion level parameter.
        /// </summary>
        [DisplayProperties("Date,Value")]
        public PriceCurve Reversion_Level
        {
            get { return fRevLevel;   } set { fRevLevel.Assign(value);    }
        }

        /// <summary>
        /// The process evolution time is adjusted by the difference between the base valuation date and the last rollover date.
        /// </summary>
        public TDate Last_Rollover_Date { get; set; }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (OUForwardSpreadModel)to;

            // Properties
            obj.Volatility = this.Volatility;
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Reversion_Level = this.Reversion_Level;
            obj.Last_Rollover_Date = this.Last_Rollover_Date;

            // Fields
            obj.fLastT = this.fLastT;
            obj.fLastExpAt = this.fLastExpAt;
            obj.fVolIsConstant = this.fVolIsConstant;
            obj.fSpotVolsByTime = this.fSpotVolsByTime;
            obj.fOffset = this.fOffset;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        /// <remarks>
        /// Base implementation does nothing.
        /// When registering Risk Factors, if the Risk Factor has a one to one match with the a Correlated Normal, 
        /// you can allow the framework to Generate the paths for the RiskFactor by using riskFactors.Register(). 
        /// If there is not a one to one match, you should use riskFactors.RegisterCorrelatedNormal and riskFactors.RegisterFactor, 
        /// storing references to the Correlated Normals and Risk Factors (and whether or not the Risk Factors already existed), 
        /// and then generate the paths in the GeneratePaths method for any Risk Factors which did not already exist.
        /// </remarks>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess = riskFactors.Register<ForwardSpreadProcess>(fID);
            fProcess.Reversion_Speed = fRevSpeed;

            // check whether volatility is a constant: if it is then calculation
            // of stochastic component to simulated value can be sped up a lot
            fVolIsConstant = true;
            for (int i = 1; i < fVol.Count; ++i)
            {
                if (fVol.Y[i] != fVol.Y[i - 1])
                {
                    fVolIsConstant = false;
                    break;
                }
            }
        }

        /// <summary>
        /// Clear any caches and prepare for calculation.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            fLastExpAt = 1.0;
            fLastT = 0.0;

            if (!fVolIsConstant)
            {
                fOffset = Last_Rollover_Date < factors.BaseDate && Last_Rollover_Date != 0 ? CalcUtils.DaysToYears(factors.BaseDate - Last_Rollover_Date) : 0.0;

                // cache volatility curve indexed by time relative to base date, rather than by date
                if (fSpotVolsByTime == null || fSpotVolsByTime.Count == 0)
                {
                    fSpotVolsByTime = new PriceCurve();
                    for (int i = 0; i < Volatility.Count; ++i)
                    {
                        double time = CalcUtils.DaysToYears(Volatility.X[i] - factors.BaseDate);
                        if (time > 0)
                            fSpotVolsByTime[time] = Volatility.Y[i];
                    }

                    if (fSpotVolsByTime.Count == 0)
                        throw new AnalyticsException("OU forward spread TS model must specify at least one non-historical volatility.");
                }
            }
        }

        /// <summary>
        /// Get forward price as of time <paramref name="t"/> for delivery <paramref name="priceDate"/> bypassing data cache.
        /// </summary>
        /// <param name="priceDate">Delivery time.</param>
        /// <remarks>
        /// Note that priceDate is a date, but t is a year fraction relative to the simulation base date.
        /// </remarks>
        protected override void CalculateValue(Vector vout, double t, TDate priceDate)
        {
            double priceTime = CalcUtils.DaysToYears(priceDate - fPriceFactor.fParent.BaseDate);
            double drift = Reversion_Level[priceDate];

            if (t > priceTime)
            {
                // if historical prices are requested, simulate only up to the date they were fixed.
                t = priceTime;
            }

            if (t != fLastT)
            {
                fLastExpAt = Math.Exp(-Reversion_Speed * t);
                fLastT = t;
            }

            StochasticIntegral(vout, t, priceTime);

            vout.Add((fPriceFactor as ForwardPrice).Curve[(float)priceDate] * fLastExpAt + drift * (1.0 - fLastExpAt));
        }

        /// <summary>
        /// Set the reversion speed parameter, coercing small magnitudes to zero.
        /// </summary>
        private void SetReversionSpeed(double value)
        {
            if (Math.Abs(value) >= CalcUtils.MinReversionRate)
                fRevSpeed = value;
            else
                fRevSpeed = 0.0;

            // Also set the risk factor parameter.
            if (fProcess != null)
                fProcess.Reversion_Speed = fRevSpeed;
        }

        /// <summary>
        /// Calculate stochastic integral int_0^t { vol(s).dY(s) }
        /// </summary>
        private void StochasticIntegral(Vector vout, double t, double priceTime)
        {
            if (t <= 0.0)
            {
                vout.Clear();
                return;
            }

            VectorCurve path = fProcess.Path();

            if (fVolIsConstant)
            {
                path.GetValue(vout, t);
                vout.MultiplyBy(Volatility[0]);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                var integratedVol = new VectorCurve(vout.Count, VectorType.Double, VectorAllocation.AllocateFromCache(cache), path.Count);
                CalcUtils.OUStochasticIntegral(integratedVol, fSpotVolsByTime, path, priceTime, fOffset);
                integratedVol.GetValue(vout, t);
            }
        }
    }
}