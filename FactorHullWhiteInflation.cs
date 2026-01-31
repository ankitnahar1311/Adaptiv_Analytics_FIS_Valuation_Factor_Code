// <summary>
// Risk Factor, Price model and model parameters price factor for correlated inflation 1 factor Hull White model.
// </summary>

using System;
using System.ComponentModel;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Parameters for correlated inflation Hull White 1 factor model.
    /// </summary>
    [Serializable]
    [DisplayName("Hull White 1 Factor Inflation Model Parameters")]
    public class HullWhite1FactorInflationModelParameters : PriceFactor
    {
        private double fInterestRateAlpha;

        private double fInflationAlpha;

        private double fCorrelation;

        /// <summary>
        /// Initialises a new instance of the <c>HullWhite1FactorInflationModelParameters</c> class.
        /// </summary>
        public HullWhite1FactorInflationModelParameters()
        {
            Interest_Rate = string.Empty;
        }

        /// <summary>
        /// Gets or sets the mean reversion rate Alpha for the interest rate.
        /// </summary>
        public double Interest_Rate_Alpha
        {
            get
            {
                return fInterestRateAlpha;
            }
            set
            {
                fInterestRateAlpha = Math.Abs(value) >= CalcUtils.MinReversionRate ? value : 0.0;
            }
        }

        /// <summary>
        /// Gets or sets the mean reversion rate Alpha for the inflation rate.
        /// </summary>
        public double Inflation_Alpha
        {
            get
            {
                return fInflationAlpha;
            }
            set
            {
                fInflationAlpha = Math.Abs(value) >= CalcUtils.MinReversionRate ? value : 0.0;
            }
        }

        /// <summary>
        /// Gets or sets the volatility of the interest rate.
        /// </summary>
        public double Interest_Rate_Sigma
        {
            get;
            set;
        }

        /// <summary>
        /// Gets or sets the volatility of the inflation rate.
        /// </summary>
        public double Inflation_Sigma
        {
            get;
            set;
        }

        /// <summary>
        /// For one factor (or two factor) interest rate Hull White models, this is the correlation between the inflation Hull White risk factor and the interest rate Hull White risk factor (or first Hull White risk factor).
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
        /// Gets or sets the ID of the interest rate.
        /// </summary>
        public string Interest_Rate
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor target)
        {
            base.CopyTo(target);
            var obj = (HullWhite1FactorInflationModelParameters)target;

            obj.Inflation_Alpha = Inflation_Alpha;
            obj.Interest_Rate_Alpha = Interest_Rate_Alpha;
            obj.Inflation_Sigma = Inflation_Sigma;
            obj.Interest_Rate_Sigma = Interest_Rate_Sigma;
            obj.Correlation = Correlation;
            obj.Interest_Rate = Interest_Rate;
        }

        /// <inheritdoc />
        public override string[] GetPointIDs()
        {
            return new[] { "Interest_Rate_Alpha", "Inflation_Alpha", "Interest_Rate_Sigma", "Inflation_Sigma", "Correlation" };
        }

        /// <inheritdoc />
        public override Vector[] PointValues(Func<Vector> alloc, double t)
        {
            return DeterministicModelUtils.ConvertScalarCollectionToVectorArray(alloc, Interest_Rate_Alpha, Inflation_Alpha, Interest_Rate_Sigma, Inflation_Sigma, Correlation);
        }
    }

    /// <summary>
    /// Correlated inflation Hull White 1 factor model.
    /// </summary>
    [Serializable]
    [DisplayName("Hull White 1 Factor Implied Inflation Model")]
    public class HullWhite1FactorImpliedInflationModel : InterestRateModel, IOverrideCorrelations
    {
        [NonSerialized]
        public HullWhiteProcess fProcess;

        protected HullWhite1FactorInflationModelParameters fModelParameters = new HullWhite1FactorInflationModelParameters();

        /// <summary>
        /// Constant market price of risk.
        /// </summary>
        public double Lambda
        {
            get;
            set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (HullWhite1FactorImpliedInflationModel)to;
            obj.fModelParameters = fModelParameters;
            obj.Lambda = Lambda;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fProcess = riskFactors.Register<HullWhiteProcess>(fID);
            fProcess.Reversion_Speed = fModelParameters.Inflation_Alpha;
        }

        /// <summary>
        /// Register any price factors that this price model depends on.
        /// </summary>
        public override void RegisterDependent(PriceFactorList list)
        {
            base.RegisterDependent(list);
            fModelParameters = list.Register<HullWhite1FactorInflationModelParameters>(fID);
        }

        /// <summary>
        /// Inflation discount factor at time t for maturity time u.
        /// </summary>
        public override void GetValue(Vector vout, double t, double u)
        {
            var curve = fPriceFactor.GetVectorCurve();

            if (t <= 0.0)
            {
                double uMinusT = u - t;
                vout.Assign(VectorMath.Exp(-curve[uMinusT] * (uMinusT)));
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector timeZeroDiscountFactorExponent = cache.Get(curve[t] * t - curve[u] * u);
                var cachedResults = new AlphaValues(fModelParameters.Inflation_Alpha, t, u);

                fProcess.Path().GetValue(vout, t);
                Vector drift = cache.Get(timeZeroDiscountFactorExponent + GetH(cachedResults, t) + GetA(cachedResults, t, u) + GetC(cachedResults, t, u));
                Vector vol = cache.Get(GetVol(cachedResults));

                VectorEngine.Current.Maths.HullWhite(vout, vout, vol, drift); // assigns vout to exp (drift - vol * vout)
            }
        }

        /// <summary>
        /// Get vector of discount factors that deflate prices from t back to u using realized interest rates.
        /// </summary>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            TimeGridDeflation(vout, t, u, fProcess.Path().X);
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }

        /// <summary>
        /// Override risk factor correlations with any available implied correlations by calling 'setCorrelation'.
        /// </summary>
        public bool OverrideRiskFactorCorrelations(SetCorrelation setCorrelation)
        {
            string correlatedNormalInterestRateKey = string.Format("{0}.{1}.F1", GaussianHJMModel.ModelName, fModelParameters.Interest_Rate);
            string correlatedNormalInflationRateKey = string.Format("{0}.{1}", typeof(HullWhiteProcess).Name, fID);

            return setCorrelation(correlatedNormalInterestRateKey, correlatedNormalInflationRateKey, fModelParameters.Correlation);
        }

        /// <summary>
        /// Gets B.
        /// </summary>
        protected static double GetB(AlphaValues alphaValues, double alpha)
        {
            return (1 - (alphaValues.ExpMinusAlphaU / alphaValues.ExpMinusAlphaT)) / alpha;
        }

        /// <summary>
        /// Gets K.
        /// </summary>
        protected static double GetK(double alpha, double expMinusAlphaT, double expMinusAlphaU)
        {
            return (1 - expMinusAlphaT + expMinusAlphaU - expMinusAlphaU / expMinusAlphaT) / alpha;
        }

        /// <summary>
        /// Gets Exp(-alpha * time).
        /// </summary>
        protected static double GetExpMinusAlphaTime(double alpha, double time)
        {
            return Math.Exp(-alpha * time);
        }

        /// <summary>
        /// Gets H.
        /// </summary>
        protected double GetH(AlphaValues inflationAlphaValues, double t)
        {
            if (fModelParameters.Inflation_Alpha == 0.0)
                return -Lambda * fModelParameters.Inflation_Sigma * t * (inflationAlphaValues.UMinusT);

            return -Lambda * fModelParameters.Inflation_Sigma * inflationAlphaValues.KAlpha / fModelParameters.Inflation_Alpha;
        }

        /// <summary>
        /// Gets A.
        /// </summary>
        protected double GetA(AlphaValues inflationAlphaValues, double t, double u)
        {
            if (fModelParameters.Inflation_Alpha == 0.0)
                return fModelParameters.Inflation_Sigma * fModelParameters.Inflation_Sigma / 2.0 * t * u * (inflationAlphaValues.UMinusT);

            double kTwoAlphaInflation = GetK(2.0 * fModelParameters.Inflation_Alpha, inflationAlphaValues.ExpMinusAlphaT * inflationAlphaValues.ExpMinusAlphaT, inflationAlphaValues.ExpMinusAlphaU * inflationAlphaValues.ExpMinusAlphaU);

            return fModelParameters.Inflation_Sigma * fModelParameters.Inflation_Sigma / (2.0 * fModelParameters.Inflation_Alpha * fModelParameters.Inflation_Alpha) * (2.0 * inflationAlphaValues.KAlpha - kTwoAlphaInflation);
        }

        /// <summary>
        /// Gets C.
        /// </summary>
        protected double GetC(AlphaValues inflationAlphaValues, double t, double u)
        {
            if (fModelParameters.Inflation_Alpha == 0.0)
            {
                if (fModelParameters.Interest_Rate_Alpha == 0.0)
                {
                    return -fModelParameters.Correlation * fModelParameters.Inflation_Sigma * fModelParameters.Interest_Rate_Sigma * t * u * (inflationAlphaValues.UMinusT);
                }

                return GetCIfOneAlphaIsZero(new AlphaValues(fModelParameters.Interest_Rate_Alpha, t, u), fModelParameters.Interest_Rate_Alpha, t, u);
            }

            if (fModelParameters.Interest_Rate_Alpha == 0.0)
            {
                return GetCIfOneAlphaIsZero(inflationAlphaValues, fModelParameters.Inflation_Alpha, t, u);
            }

            double kAlphaInterestRate = GetK(fModelParameters.Interest_Rate_Alpha, GetExpMinusAlphaTime(fModelParameters.Interest_Rate_Alpha, t), GetExpMinusAlphaTime(fModelParameters.Interest_Rate_Alpha, u));
            double kAlphaInflationPlusInterestRate = GetK(fModelParameters.Inflation_Alpha + fModelParameters.Interest_Rate_Alpha, GetExpMinusAlphaTime(fModelParameters.Inflation_Alpha + fModelParameters.Interest_Rate_Alpha, t), GetExpMinusAlphaTime(fModelParameters.Inflation_Alpha + fModelParameters.Interest_Rate_Alpha, u));

            return -fModelParameters.Correlation * fModelParameters.Inflation_Sigma * fModelParameters.Interest_Rate_Sigma / (fModelParameters.Inflation_Alpha * fModelParameters.Interest_Rate_Alpha) * (inflationAlphaValues.KAlpha + kAlphaInterestRate - kAlphaInflationPlusInterestRate);
        }

        /// <summary>
        /// Gets C if one alpha is zero.
        /// </summary>
        protected double GetCIfOneAlphaIsZero(AlphaValues alphaValues, double nonZeroAlpha, double t, double u)
        {
            return -fModelParameters.Correlation * fModelParameters.Inflation_Sigma * fModelParameters.Interest_Rate_Sigma / nonZeroAlpha * (t * alphaValues.UMinusT + (alphaValues.KAlpha + (u * alphaValues.ExpMinusAlphaU - t * alphaValues.ExpMinusAlphaT - (alphaValues.UMinusT) * alphaValues.ExpMinusAlphaU / alphaValues.ExpMinusAlphaT)) / nonZeroAlpha);
        }

        /// <summary>
        /// Gets multiplier of the standard OU process.
        /// </summary>
        protected double GetVol(AlphaValues results)
        {
            if (fModelParameters.Inflation_Alpha == 0.0)
            {
                return fModelParameters.Inflation_Sigma * (results.UMinusT);
            }

            return fModelParameters.Inflation_Sigma * GetB(results, fModelParameters.Inflation_Alpha);
        }

        /// <summary>
        /// Caches intermediate values that use alpha.
        /// </summary>
        protected struct AlphaValues
        {
            /// <summary>
            /// Initializes a new instance of the <see cref="AlphaValues"/> struct.
            /// </summary>
            public AlphaValues(double alpha, double t, double u)
                : this()
            {
                UMinusT   = u - t;
                ExpMinusAlphaT = GetExpMinusAlphaTime(alpha, t);
                ExpMinusAlphaU = GetExpMinusAlphaTime(alpha, u);
                KAlpha    = alpha != 0.0 ? GetK(alpha, ExpMinusAlphaT, ExpMinusAlphaU) : 0.0;
            }

            /// <summary>
            /// Gets or sets exp -alphaInflation * t, t = valuation time.
            /// </summary>
            public double ExpMinusAlphaT
            {
                get;
                private set;
            }

            /// <summary>
            /// Gets or sets exp -alphaInflation * u, u = discounting horizon.
            /// </summary>
            public double ExpMinusAlphaU
            {
                get;
                private set;
            }

            /// <summary>
            /// Gets or sets K_AlphaInflation.
            /// </summary>
            public double KAlpha
            {
                get;
                private set;
            }

            /// <summary>
            /// Gets or sets u - t.
            /// </summary>
            public double UMinusT
            {
                get;
                private set;
            }
        }
    }
}