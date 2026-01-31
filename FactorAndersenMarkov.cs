/// <author>
/// Philip Koop
/// </author>
/// <owner>
/// Philip Koop, Al Wilkins
/// </owner>
/// <summary>
/// 2-factor commodity forward price diffusion model with seasonality.
/// </summary>
using System;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// First Andersen process risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Forward Price Process 1")]
    public class AndersenProcess1 : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Second Andersen process risk factor.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("Andersen Markov Forward Price Process 2")]
    public class AndersenProcess2 : RiskFactor
    {
        // This factor is stressed and evolved explicity by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Model forward commodity prices with a 2-factor Markov diffusion model incorporating
    /// seasonality.
    /// </summary>
    /// <remarks>
    /// Ref: Andersen, L., "Markov Models for Commodity Futures: Theory and Practice", 2008
    /// Section 7, "Markov Diffusion Model". We use the d(T) = 0 parameterization with a
    /// 1st-order Euler discretization.
    /// </remarks>
    [Serializable,
    System.ComponentModel.DisplayName("Andersen Forward Price Model")]
    public class AndersenForwardPriceModel : ForwardPriceModel
    {
        public const string CorrelatedNormalFactor1Type = "AndersenFactor1";
        public const string CorrelatedNormalFactor2Type = "AndersenFactor2";

        [NonSerialized] protected CorrelatedNormal fCorrelatedNormal1;
        [NonSerialized] protected CorrelatedNormal fCorrelatedNormal2;

        protected AndersenProcess1 fStateProcess1;
        protected AndersenProcess2 fStateProcess2;

        protected RateCurve         fDrift              = new RateCurve();
        protected RateCurve         fSeasonalAdjustment = new RateCurve();

        /// <summary>
        /// Reversion speed
        /// </summary>
        private double fKappa = 0.0;

        /// <summary>
        /// Contributes to the short volatility and controls long-short correlation.
        /// </summary>
        public double Vol_1
        {
            get; set;
        }

        /// <summary>
        /// Contributes to the short volatility
        /// </summary>
        public double Vol_2
        {
            get; set;
        }

        /// <summary>
        /// Controls the long volatility
        /// </summary>
        public double Vol_Long_Term
        {
            get; set;
        }

        /// <summary>
        /// The mean-reversion speed.
        /// </summary>
        public double Reversion_Speed
        {
            get { return fKappa; } set { SetKappa(value); }
        }

        /// <summary>
        /// Mu(T) is a drift adjustment function, with T relative time.
        /// Set to zero for risk-neutral measure. Not present in the Andersen paper.
        /// </summary>
        public RateCurve Drift
        {
            get { return fDrift; } set { fDrift.Assign(value); }
        }

        /// <summary>
        /// Exp(Seasonal_Adjustment(T)) is a seasonal adjustment function, with T a relative time. Set to a curve
        /// with only a zero entry for no seasonality.
        /// </summary>
        public RateCurve Seasonal_Adjustment
        {
            get { return fSeasonalAdjustment; } set { fSeasonalAdjustment.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (AndersenForwardPriceModel)to;

            // Properties
            obj.Vol_1 = this.Vol_1;
            obj.Vol_2 = this.Vol_2;
            obj.Vol_Long_Term = this.Vol_Long_Term;
            obj.Reversion_Speed = this.Reversion_Speed;
            obj.Drift = this.Drift;
            obj.Seasonal_Adjustment = this.Seasonal_Adjustment;

            // Fields
            obj.fStateProcess1 = this.fStateProcess1;
            obj.fStateProcess2 = this.fStateProcess2;
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            string id1 = CorrelatedNormalFactor1Type + FactorID.CodeSeparator + fID;
            string id2 = CorrelatedNormalFactor2Type + FactorID.CodeSeparator + fID;
            fStateProcess1 = riskFactors.RegisterFactor<AndersenProcess1>(id1);
            fStateProcess2 = riskFactors.RegisterFactor<AndersenProcess2>(id2);
            fCorrelatedNormal1 = riskFactors.RegisterCorrelatedNormal(id1);
            fCorrelatedNormal2 = riskFactors.RegisterCorrelatedNormal(id2);
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);

            if (fStateProcess1.AlreadyHasPath() && fStateProcess2.AlreadyHasPath())
                return;

            VectorCurve normalValues1 = fCorrelatedNormal1.Normals;
            VectorCurve normalValues2 = fCorrelatedNormal2.Normals;

            PriceFactorList priceFactors = generator.PriceFactors;
            if (priceFactors.NumScenarios < 1)
                return;

            TimeGridIterator scenarioGrid = generator.TimeIterator();
            VectorCurve path1 = generator.InitialiseRiskFactorPath(fStateProcess1);
            VectorCurve path2 = generator.InitialiseRiskFactorPath(fStateProcess2);

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                double over2k = Reversion_Speed == 0.0 ? 0.0 : 0.5 / Reversion_Speed;

                Vector n1   = cache.Get();
                Vector n2   = cache.Get();

                Vector z1   = cache.Get();
                Vector z1Lagged = cache.GetClear();
                Vector z2   = cache.Get();
                Vector z2Lagged = cache.GetClear();

                // The first scenario grid value is assumed to be zero; zero vector already appended there, so we skip it.
                scenarioGrid.Next();
                int index = 0;
                while (scenarioGrid.Next())
                {
                    double dt           = generator.IsPathDependant ? scenarioGrid.Delta : scenarioGrid.T;
                    double rootDt       = Math.Sqrt(dt);
                    double expMinusKdt  = Math.Exp(-Reversion_Speed * dt);
                    double vol          = Math.Sqrt(Vol_1 * Vol_1 + Vol_2 * Vol_2) * (Reversion_Speed == 0.0 ? rootDt : Math.Sqrt((1.0 - expMinusKdt * expMinusKdt) * over2k));

                    if (generator.IsPathDependant)
                        ++index;

                    n1.Assign(normalValues1.Y[index]);
                    n2.Assign(normalValues2.Y[index]);

                    double cov = Vol_1 * (Reversion_Speed == 0.0 ? dt : (1.0 - expMinusKdt) / Reversion_Speed);
                    double rho = cov / (vol * rootDt);
                    z1.Assign(expMinusKdt * z1Lagged + vol * (rho * n1 + Math.Sqrt(1.0 - rho * rho) * n2));
                    path1.AppendVector(scenarioGrid.T, z1);

                    z2.Assign(z2Lagged + Vol_Long_Term * (n1 * rootDt));
                    path2.AppendVector(scenarioGrid.T, z2);

                    if (generator.IsPathDependant)
                    {
                        z1Lagged.DestructiveAssign(z1);
                        z2Lagged.DestructiveAssign(z2);
                    }
                }
            }
        }

        /// <summary>
        /// Return forward price for delivery on price date from the perspective of time t.
        /// </summary>
        ///  <remark>
        /// Note that priceDate is a date, but t is a year fraction relative to the simulation base date.
        /// </remark>
        protected override void CalculateValue(Vector vout, double t, TDate priceDate)
        {
            vout.Assign(Math.Log(fPriceFactor.Curve[priceDate]));

            double priceTime = CalcUtils.DaysToYears(fPriceFactor.Curve.GetNextPoint(priceDate) - fPriceFactor.fParent.BaseDate);

            if (t > priceTime)
                t = priceTime; // if historical prices are requested, simulate only up to the date they were fixed

            if (t > 0.0)
            {
                double expAlphaT       = Math.Exp(fSeasonalAdjustment[priceTime]);
                double expKappat       = Math.Exp(Reversion_Speed * t);
                double expMinusKappaT  = Math.Exp(-Reversion_Speed * priceTime);

                using (var cache = Vector.Cache(fParent.NumScenarios))
                {
                    Vector z1 = cache.Get();
                    Vector z2 = cache.Get();

                    fStateProcess1.Path().GetValue(z1, t);
                    fStateProcess2.Path().GetValue(z2, t);

                    vout.AddProduct(expAlphaT * expKappat * expMinusKappaT, z1);
                    vout.AddProduct(expAlphaT, z2);

                    double variance;
                    if (Reversion_Speed != 0.0)
                        variance = (expMinusKappaT * expMinusKappaT * (expKappat * expKappat - 1.0) * (Vol_1 * Vol_1 + Vol_2 * Vol_2) + 4.0 * expMinusKappaT * (expKappat - 1.0) * Vol_1 * Vol_Long_Term + 2.0 * Vol_Long_Term * Vol_Long_Term * Reversion_Speed * t) / (2.0 * Reversion_Speed);
                    else
                        variance = (Vol_1 * Vol_1 + Vol_2 * Vol_2 + Vol_Long_Term * Vol_Long_Term + 2.0 * Vol_1 * Vol_Long_Term) * t;

                    vout.Add(fDrift[priceTime] * t - 0.5 * expAlphaT * expAlphaT * variance);
                }
            }

            vout.AssignExp(vout);
        }

        /// <summary>
        /// Reversion speed property setter that enforces minimum absolute value for non-zero rates.
        /// </summary>
        /// <remarks>
        /// We coerce small absolute values of the reversion rate to zero because in any case we
        /// would not want to divide by them - we would treat them as zero anyway.
        /// </remarks>
        private void SetKappa(double value)
        {
            fKappa = Math.Abs(value) >= CalcUtils.MinReversionRate ? value : 0.0;
        }
    }
}