using System;
using System.Collections.Generic;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Risk factor for 1-factor mean reversion of forward price spreads using
    /// a term-structure of mean reversion speeds.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Ornstein Uhlenbeck Forward Spread TS Process")]
    public class ForwardSpreadTSProcess : MultiOrnsteinUhlenbeckTSProcess
    {
    }

    /// <summary>
    /// 1-factor mean reverting model for forward price spreads, using a term-structure
    /// of volatility and a term-structure of mean-reversion speeds.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Ornstein Uhlenbeck Forward Spread TS Model")]
    public class OUForwardSpreadTSModel : ForwardPriceModel
    {
        [NonSerialized]
        protected ForwardSpreadTSProcess fProcess = null;
        protected PriceCurve fVol = new PriceCurve();
        protected PriceCurve fRevLevel = new PriceCurve();
        protected PriceCurve fRevSpeed = new PriceCurve();
        [NonSerialized]
        protected PriceCurve fSpotVolsByTime = null;
        [NonSerialized]
        protected double fOffset = 0.0;

        [DisplayProperties("Date,Value")]
        public PriceCurve Volatility
        {
            get { return fVol;        } set { fVol.Assign(value);         }
        }

        [DisplayProperties("Date,Value")]
        public PriceCurve Reversion_Speed
        {
            get { return fRevSpeed;   } set { fRevSpeed.Assign(value);    }
        }

        [DisplayProperties("Date,Value")]
        public PriceCurve Reversion_Level
        {
            get { return fRevLevel;   } set { fRevLevel.Assign(value);    }
        }

        public TDate Last_Rollover_Date
        {
            get;                        set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (OUForwardSpreadTSModel)to;

            // Properties
            obj.Volatility = this.Volatility;
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Reversion_Level = this.Reversion_Level;
            obj.Last_Rollover_Date = this.Last_Rollover_Date;

            // Fields
        }

        /// <summary>
        /// Validate the model properties.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            if (Volatility == null || Volatility.Count < 1)
                errors.Add(ErrorLevel.Error, string.Format("At least one Volatility required for {0} {1}.", fID, Property.DisplayName(GetType())));

            if (Reversion_Level == null || Reversion_Level.Count < 1)
                errors.Add(ErrorLevel.Error, string.Format("At least one Reversion Level required for {0} {1}.", fID, Property.DisplayName(GetType())));

            if (Reversion_Speed == null || Reversion_Speed.Count < 1)
                errors.Add(ErrorLevel.Error, string.Format("At least one Reversion Speed required for {0} {1}.", fID, Property.DisplayName(GetType())));
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList RiskFactors)
        {
            fProcess = RiskFactors.Register<ForwardSpreadTSProcess>(fID);
        }

        /// <summary>
        /// Reset cached values on change of scenario
        /// </summary>
        public override void Prepare(PriceFactorList Factors)
        {
            base.Prepare(Factors);
            fOffset = Last_Rollover_Date < Factors.BaseDate && Last_Rollover_Date != 0 ? CalcUtils.DaysToYears(Factors.BaseDate - Last_Rollover_Date) : 0.0;

            BuildIntegratedReversionSpeedCurves(Factors.BaseDate);
            fProcess.EvolveSubsidiaries();

            // Extend the volatility curve if necessary so that it is defined for all forward price dates
            PriceCurve volatility = new PriceCurve();
            volatility.Assign(Volatility);
            double lastDate = volatility.LastX();
            double lastVol  = volatility.LastY();
            if (lastDate < Factors.BaseDate)
                volatility[Factors.BaseDate] = lastVol;
            if (lastDate < fPriceFactor.Curve.LastX())
                volatility[fPriceFactor.Curve.LastX()] = lastVol;

            // cache volatility curve indexed by time relative to base date, rather than by date
            fSpotVolsByTime = new PriceCurve();
            for (int i = 0; i < volatility.Count; ++i)
            {
                double time = CalcUtils.DaysToYears(volatility.X[i] - Factors.BaseDate);
                if (time > 0)
                    fSpotVolsByTime[time] = volatility.Y[i];
            }
        }

        /// <summary>
        /// Get forward spread as of time t for delivery on priceDate.
        /// </summary>
        protected override void CalculateValue(Vector vout, double t, TDate priceDate)
        {
            double priceTime = CalcUtils.DaysToYears(priceDate - fPriceFactor.fParent.BaseDate);
            double drift = Reversion_Level[priceDate];

            if (t > priceTime)
            {
                t = priceTime; // if historical prices are requested, simulate only up to the date they were fixed
            }

            DoubleCurve integratedReversionSpeed;
            VectorCurve riskFactorProcess;
            fProcess.GetPathAndReversionSpeed(priceDate, out riskFactorProcess, out integratedReversionSpeed);
            double exp = Math.Exp(-integratedReversionSpeed[t]);

            StochasticIntegral(vout, t, priceTime, riskFactorProcess);
            vout.Add((fPriceFactor as ForwardPrice).Curve[priceDate] * exp + drift * (1 - exp));
        }

        /// <summary>
        /// Use the spot term-structure of mean-reversion speeds (a model parameter, alpha(t)) to build
        /// a term-structure of integrated mean reversion speeds for each delivery horizon; A(t,T), where
        /// the set of delivery horizons {T} is taken to be those dates for which a spot mean-reversion
        /// speed is specified. Cache this data on the risk factor.
        /// </summary>
        private void BuildIntegratedReversionSpeedCurves(double baseDate)
        {
            VectorCurveGeneral linear = new VectorCurveGeneral(1, VectorType.Double);
            Dictionary<double, DoubleCurveGeneral> integratedReversionSpeeds = new Dictionary<double, DoubleCurveGeneral>();

            // Extend the reversion speed curve if necessary so that it is defined for all forward price dates
            PriceCurve revSpeed = new PriceCurve();
            revSpeed.Assign(fRevSpeed);
            double lastDate  = revSpeed.LastX();
            double lastSpeed = revSpeed.LastY();
            if (lastDate < baseDate)
                revSpeed[baseDate] = lastSpeed;
            if (lastDate < fPriceFactor.Curve.LastX())
                revSpeed[fPriceFactor.Curve.LastX()] = lastSpeed;

            // build spot reversion speeds by time, rather than date
            PriceCurve revSpeedsByTime = new PriceCurve();
            for (int i = 0; i < revSpeed.Count; ++i)
                revSpeedsByTime[CalcUtils.DaysToYears(revSpeed.X[i] - baseDate)] = revSpeed.Y[i];

            using (var cache = Vector.Cache(1))
            {
                // Build a straight line, Y(t) = t, to use in the Stieltjes integral so we can
                // integrate int_0^t alpha(t)dt = A(t) to get the integrated reversion speed curve.
                linear.AppendVector(0.0, cache.Get(0.0));
                linear.AppendVector(revSpeedsByTime.LastX(), cache.Get(revSpeedsByTime.LastX()));

                for (int i = 0; i < revSpeed.Count; ++i)
                {
                    double time = revSpeedsByTime.X[i];
                    if (time >= 0)
                    {
                        var integratedReversionSpeed = new DoubleCurveGeneral();
                        CalcUtils.OUStochasticIntegral(integratedReversionSpeed, revSpeedsByTime, linear, time, fOffset, 0);
                        integratedReversionSpeeds.Add(revSpeed.X[i], integratedReversionSpeed);
                    }
                }
            }

            // Attach integrated curves to risk factor process.
            fProcess.IntegratedReversionSpeeds = integratedReversionSpeeds;
        }

        /// <summary>
        /// Calculate stochastic integral int_0^t { vol(s).dY(s) }
        /// where Y is the riskFactorProcess curve.
        /// </summary>
        private void StochasticIntegral(Vector vout, double t, double priceTime, VectorCurve riskFactorProcess)
        {
            if (t <= 0)
            {
                vout.Assign(0.0);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                var integratedVol = new VectorCurve(vout.Count, VectorType.Double, VectorAllocation.AllocateFromCache(cache));
                CalcUtils.OUStochasticIntegral(integratedVol, fSpotVolsByTime, riskFactorProcess, priceTime, fOffset);
                integratedVol.GetValue(vout, t);
            }
        }
    }
}