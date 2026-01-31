/// <author>
/// Philip Koop
/// </author>
/// <owner>
/// Philip Koop, Alastair Wilkins
/// </owner>
/// <summary>
/// Price models based on plain (arithmetic) brownian motion. 
/// </summary>
using System;
using System.Collections;
using System.Collections.Generic;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// The credit conditioning process is a Wiener process but overrides Quantile() to return
    /// a process value below the default threshold.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Counterparty Credit Conditioning Process")]
    public class CreditConditioningProcess : WienerProcess
    {
        protected ProbabilityCurve fCurve = new ProbabilityCurve();

        public ProbabilityCurve Curve
        {
            get { return fCurve; } set { fCurve.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (CreditConditioningProcess)to;

            // Properties
            obj.Curve = this.Curve;

            // Fields
        }

        /// <summary>
        /// Return the process value corresponding to Q standard deviations at time t.
        /// </summary>
        /// <param name="q"># of standard deviations in marginal time t distribution</param>
        /// <param name="t">simulation time</param>
        /// <returns></returns>
        public override void Quantile(Vector vout, Vector q, double t)
        {
            if (t <= 0)
            {
                vout.Clear();
            }
            else
            {
                double pd = 1.0 - Math.Exp(-fCurve[t]);
                if (pd <= 0.0)
                    throw new AnalyticsException("Invalid hazard rate curve: finite default probability required");

                DriverVol(vout, t);
                vout.Assign(VectorMath.CdfNormInv(pd * VectorMath.CdfNorm(q)) * vout);
            }
        }
    }

    /// <summary>
    /// Dummy model to allow simulations to be conditioned by terminal default of the counterparty.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Counterparty Conditioning Credit Rating Model")]
    public class ConditioningCreditRatingModel : CreditRatingModel
    {
        [NonSerialized]
        public CreditConditioningProcess Process = null;

        protected ProbabilityCurve fCurve = new ProbabilityCurve();

        public ProbabilityCurve Curve
        {
            get { return fCurve; } set { fCurve.Assign(value); }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (ConditioningCreditRatingModel)to;

            // Properties
            obj.Curve = this.Curve;

            // Fields
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        /// <param name="RiskFactors">Simulation risk factor list</param>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            Process = riskFactors.RegisterConditioning<CreditConditioningProcess>(fID);
            if (fPriceFactor != null) Process.Curve.Assign(Curve);
        }

        /// <summary>
        /// Returns the vector of horizon times for which default was forced.
        /// </summary>
        /// <remarks>
        /// This should always be the simulation horizon.
        /// </remarks>
        public override void DefaultTime(Vector vout)
        {
            double time = DefaultTime();
            vout.Assign(time);
        }

        /// <summary>
        /// Returns the vector of times (yearcount from base date) of the first transitions.
        /// </summary>
        /// <remarks>
        /// Default is the only transition possible in this model.
        /// </remarks>
        public override void FirstTransitionTime(Vector vout)
        {
            DefaultTime(vout);
        }

        /// <summary>
        /// Returns vector of Nondefault for t less than the horizon, Default for greater t.
        /// </summary>
        /// <param name="t">Simulation time</param>
        public override void GetValue(Vector vout, double t)
        {
            DefaultTime(vout);
            for (int i = 0; i < vout.Count; ++i)
                vout[i] = (t + CalcUtils.SMALL >= vout[i]) ? CreditRating.Default : fPriceFactor.Rating;
        }

        /// <summary>
        /// Populate price model with default parameters.
        /// </summary>
        /// <remarks>
        /// Populate the survival probability curve with something, because an empty curve
        /// corresponds to zero probability of default which is not permitted.
        /// </remarks>
        public override bool PopulateWithDefaults(MarketDataContainer marketData, ErrorList errors)
        {
            fCurve[0] = 0.0f;
            fCurve[1] = 0.01f;
            return base.PopulateWithDefaults(marketData, errors);
        }

        /// <summary>
        /// Returns the simulation time in years at which default is imposed by this model.
        /// </summary>
        private double DefaultTime()
        {
            return (Process != null) ? fParent.GetFinalHorizon() : CreditRating.TimeOfDefault.Never;
        }
    }

    /// <summary>
    /// A Wiener process that is specialized to distinguish it from other Wiener processes.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Exposure At Default Process")]
    public class EADProcess : WienerProcess
    {
    }

    /// <summary>
    /// Sample an exposure profile from an equi-probable set.
    /// </summary>
    [Serializable]
    public class DiffusionExposureAtDefaultModel : ExposureAtDefaultModel
    {
        [NonSerialized]
        public EADProcess Process = null;

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        /// <param name="RiskFactors">Simulation risk factor list</param>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            Process = riskFactors.Register<EADProcess>(fID);
        }

        public override void GetValue(Vector vout, double t)
        {
            Process.DriverValue(vout, t, t);
            fPriceFactor.GetSurface()[vout][t].Get(vout);
        }

        /// <inheritdoc />
        public override bool HasAnalyticSolution()
        {
            return true;
        }
    }

    /// <summary>
    /// A Wiener process that is specialized to distinguish it from other Wiener processes.
    /// </summary>
    [Serializable]
    public class CreditWienerProcess : WienerProcess
    {
    }

    /// <summary>
    /// Model ratings transitions by the crossings of time-varying boundaries by a
    /// multi-factor Wiener process. The underlying transition probabilities are
    /// assumed stationary and Markov.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Multi-Factor Diffusion Credit Rating Model")]
    public class DiffusionCreditRatingModel : CreditRatingModel
    {
        [NonSerialized]
        protected List<CreditWienerProcess> Processes = null;
        [NonSerialized]
        protected CreditWienerProcess Independent = null;
        protected double fEpsilon = 0;
        protected double fRoundedEpsilon = 0.0;
        protected FactorWeightList fWeights = new FactorWeightList();
        protected FactorWeightList fRoundedWeights = null;
        protected double fNormalizer = 1.0;
        protected YesNo fIsPCA = YesNo.No;
        protected VectorCurveFlatRight States = null;
        protected Vector TransitionTimes = null;
        protected Vector DefaultTimes = null;
        protected bool Renormalize = false;
        protected bool Initialized = false;

        /// <summary>
        /// Standard constructor.
        /// </summary>
        public DiffusionCreditRatingModel()
        {
            Significance_Threshold = CalcUtils.DefaultMinProcessWeight;
        }

        public double Idiosyncratic_Weight
        {
            get { return fEpsilon; } set { fEpsilon = value;                                          }
        }

        public FactorWeightList Weights
        {
            get { return fWeights; } set { fWeights.Assign(value); Renormalize = true; }
        }

        public double Significance_Threshold
        {
            get;                     set;
        }

        public YesNo PCA_Factors
        {
            get { return fIsPCA;   } set { fIsPCA = value;                                            }
        }

        /// <summary>
        /// Returns the list of factor weights accounting for rounding.
        /// </summary>
        public FactorWeightList GetRoundedWeights()
        {
            return fRoundedWeights;
        }

        /// <summary>
        /// Returns the idiosyncratic weight accounting for rounding.
        /// </summary>
        public double GetRoundedEpsilon()
        {
            return fRoundedEpsilon;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (DiffusionCreditRatingModel)to;

            // Properties
            obj.Idiosyncratic_Weight = this.Idiosyncratic_Weight;
            obj.Weights = this.Weights;
            obj.Significance_Threshold = this.Significance_Threshold;
            obj.PCA_Factors = this.PCA_Factors;

            // Fields
            obj.fRoundedEpsilon = this.fRoundedEpsilon;
            obj.fRoundedWeights = this.fRoundedWeights;
            obj.States = this.States;
            obj.TransitionTimes = this.TransitionTimes;
            obj.DefaultTimes = this.DefaultTimes;
            obj.Initialized = this.Initialized;
            obj.fNormalizer = this.fNormalizer;
        }

        /// <summary>
        /// This model depends on the transition boundaries.
        /// </summary>
        public override void RegisterDependent(PriceFactorList factors)
        {
            factors.Register<TransitionBoundaries>(TransitionMatrixCode());
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            MultiFactorModelHelper.ValidateMultiFactorWeights(errors, fWeights, Idiosyncratic_Weight, Significance_Threshold, GetKey());
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        /// <param name="riskFactors">Simulation risk factor list</param>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            MultiFactorModelHelper.GetRoundedWeights(out fRoundedWeights, out fRoundedEpsilon, fWeights, fEpsilon, PCA_Factors == YesNo.Yes, Significance_Threshold);

            Processes = new List<CreditWienerProcess>(fRoundedWeights.Count);

            foreach (var weight in fRoundedWeights)
            {
                CreditWienerProcess process = riskFactors.Register<CreditWienerProcess>(weight.Driver);
                Processes.Add(process);
            }

            Processes.Capacity = Processes.Count;

            if (fRoundedEpsilon != 0.0)
                Independent = riskFactors.RegisterIdiosyncratic<CreditWienerProcess>(new FactorID(new string[] { fID.ToString(), "IDIO" }));
            else
                Independent = null;
        }

        /// <summary>
        /// Initialze cache.
        /// </summary>
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);

            DefaultTimes = generator.DoubleCache.Get();
            DefaultTimes.Assign(CreditRating.TimeOfDefault.Never);
            TransitionTimes = generator.DoubleCache.Get();
            TransitionTimes.Assign(CreditRating.TimeOfDefault.Never);

            Initialized = false;
            TimeGridIterator tgi = generator.TimeIterator(); 

            if (generator.PriceFactors.NumScenarios < 1)
                return;

            tgi.Reset();
            int timeSteps = 0;
            while (tgi.Next())
                timeSteps++;

            if (timeSteps < 1)
                return;

            if (PCA_Factors == YesNo.No)
            {
                // regression calibration has the responsibility to normalize
                fNormalizer = 1.0;
            }
            else if (Renormalize)
            {
                // PCA calibration is unnormalized
                double sumSquares = 0;
                foreach (var weight in fRoundedWeights)
                    sumSquares += weight.Weight * weight.Weight;

                fNormalizer = Math.Sqrt(1.0 / (fRoundedEpsilon * fRoundedEpsilon + sumSquares));
                Renormalize = false;
            }

            TransitionBoundaries transitions = generator.PriceFactors.Get<TransitionBoundaries>(TransitionMatrixCode());

            States = new VectorCurveFlatRight(generator.PriceFactors.NumScenarios, VectorType.Double, VectorAllocation.AllocateFromCache(generator.DoubleCache), timeSteps);
            double oldT = 0;
            tgi.Reset();
            int i = -1;
            while (tgi.Next())
            {
                using (var cache = Vector.Cache(generator.PriceFactors.NumScenarios))
                {
                    ++i;
                    double newT = tgi.T;
                    Vector newState = cache.Get();
                    Vector oldState;
                    if (i == 0)
                    {
                        oldT = newT;
                        oldState = newState;
                        int rating = (fPriceFactor as CreditRating).Rating;
                        oldState.Assign(rating);
                        States.AppendVector(oldT, oldState);
                        if (rating == CreditRating.Default)
                            DefaultTimes.Clear();
                        continue;
                    }
                    else
                    {
                        oldState = States.Y[i - 1];
                    }

                    Vector Z = cache.Get();

                    if (Independent != null)
                    {
                        Independent.DriverValue(Z, tgi.T, tgi.T - oldT);
                        Z.MultiplyBy(fRoundedEpsilon * fNormalizer);
                    }
                    else
                        Z.Clear();

                    Vector tempZ = cache.Get();
                    for (int j = 0; j < Processes.Count; j++)
                    {
                        Processes[j].DriverValue(tempZ, tgi.T, tgi.T - oldT);
                        Z.AddProduct(fRoundedWeights[j].Weight * fNormalizer, tempZ);
                    }

                    transitions.Transition(newState, oldT, newT, Z, oldState);

                    TransitionTimes.AssignConditional(VectorMath.Abs(newState - oldState) > CalcUtils.TINY, VectorMath.Min(TransitionTimes, newT), TransitionTimes); // TransitionTimes = newState != OldState  ? Min(TransitionTimes, newT) : TransitionTimes

                    DefaultTimes.AssignConditional((VectorMath.Abs(newState - oldState) > CalcUtils.TINY) * (VectorMath.Abs(newState - CreditRating.Default) < CalcUtils.TINY), VectorMath.Min(DefaultTimes, newT), DefaultTimes); // DefaultTimes = newState != oldState && newState == CreditRating.Default ? Min(DefaultTimes, newT) : DefaultTimes

                    States.Insert(i, newT, newState);
                    oldT = newT;
                }
            }

            Initialized = true;
        }

        /// <summary>
        /// Returns the vector of credit ratings at time t
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (!Initialized)
                vout.Assign((fPriceFactor as CreditRating).Rating);
            else
                States.GetValue(vout, t);
        }

        /// <summary>
        /// Return the vector of first transition times.
        /// </summary>
        /// <returns></returns>
        public override void FirstTransitionTime(Vector vout)
        {
            vout.Assign(TransitionTimes);
        }

        /// <summary>
        /// Return the vector of default times.
        /// </summary>
        public override void DefaultTime(Vector vout)
        {
            vout.Assign(DefaultTimes);
        }
    }

    /// <summary>
    /// A Wiener process that is specialized to distinguish it from other Wiener processes.
    /// </summary>
    [Serializable]
    public class RecoveryWienerProcess : WienerProcess
    {
    }

    /// <summary>
    /// Model recovery rates with a multi-factor standard Wiener process. The value of the process at
    /// simulation time t is treated as an N(0,t) random variable; the cumulative probability of this variable
    /// is converted to a recovery rate by mapping to the distribution function:
    ///     F(r) = N(a.N_inv(r) - sqrt(1 + a^2).N_inv(r_mean))
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("Multi-Factor Diffusion Recovery Rate Model")]
    public class DiffusionRecoveryRateModel : RecoveryRateModel
    {
        public const double MinShape = 0.01;

        protected double fShape = 0;
        protected double fRoundedIdiosyncraticWeight = 0.0;
        protected FactorWeightList fWeights = new FactorWeightList();
        protected FactorWeightList fRoundedWeights = null;
        protected bool fRenormalize = true;
        [NonSerialized]
        protected List<CreditWienerProcess> Processes = null; // want to be able to share drivers with credit rating model
        [NonSerialized]
        protected RecoveryWienerProcess Independent = null; // want to be able to have credit ratings and recovery rates with the same ID
        protected double Normalizer = 1;
        protected double Z_shift = 0;

        /// <summary>
        /// Constructor.
        /// </summary>
        public DiffusionRecoveryRateModel()
        {
            Shape                = MinShape;
            Idiosyncratic_Weight = 0;
            PCA_Factors          = YesNo.No;
            Significance_Threshold = CalcUtils.DefaultMinProcessWeight;
        }

        public double Shape
        {
            get { return fShape; }    set { fShape = (value > MinShape) ? value : MinShape;             }
        }

        public double Idiosyncratic_Weight
        {
            get;                      set;
        }

        public FactorWeightList Weights
        {
            get { return fWeights; }
            set { fWeights.Assign(value); fRenormalize = true; }
        }

        public double Significance_Threshold
        {
            get;                      set;
        }

        public YesNo PCA_Factors
        {
            get;                      set;
        }

        /// <summary>
        /// Returns the list of factor weights accounting for rounding.
        /// </summary>
        public FactorWeightList GetRoundedWeights()
        {
            return fRoundedWeights;
        }

        /// <summary>
        /// Returns the idiosyncratic weight accounting for rounding.
        /// </summary>
        public double GetRoundedEpsilon()
        {
            return fRoundedIdiosyncraticWeight;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (DiffusionRecoveryRateModel)to;

            // Properties
            obj.Shape = this.Shape;
            obj.Idiosyncratic_Weight = this.Idiosyncratic_Weight;
            obj.Weights = this.Weights;
            obj.Significance_Threshold = this.Significance_Threshold;
            obj.PCA_Factors = this.PCA_Factors;

            // Fields
            obj.fRoundedIdiosyncraticWeight = this.fRoundedIdiosyncraticWeight;
            obj.fRoundedWeights = this.fRoundedWeights;
            obj.Normalizer = this.Normalizer;
            obj.Z_shift = this.Z_shift;
        }

        /// <summary>
        /// Validate the factor model parameters.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            MultiFactorModelHelper.ValidateMultiFactorWeights(errors, fWeights, Idiosyncratic_Weight, Significance_Threshold, GetKey());
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            MultiFactorModelHelper.GetRoundedWeights(out fRoundedWeights, out fRoundedIdiosyncraticWeight, fWeights, Idiosyncratic_Weight, PCA_Factors == YesNo.Yes, Significance_Threshold);

            Processes = new List<CreditWienerProcess>(fRoundedWeights.Count);

            foreach (var weight in fRoundedWeights)
            {
                CreditWienerProcess process = riskFactors.Register<CreditWienerProcess>(weight.Driver);
                Processes.Add(process);
            }

            if (fRoundedIdiosyncraticWeight != 0.0)
                Independent = riskFactors.RegisterIdiosyncratic<RecoveryWienerProcess>(new FactorID(new string[] { fID.ToString(), "IDIO" }));
            else
                Independent = null;
        }

        /// <summary>
        /// Reset cached values when risk factor scenario has changed
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);

            if (PCA_Factors == YesNo.No)
            {
                // regression calibration has the responsibility to normalize
                Normalizer = 1;
            }
            else if (fRenormalize)
            {
                // PCA calibration is unnormalized
                double sumSquares = 0;
                foreach (var weight in fRoundedWeights)
                    sumSquares += weight.Weight * weight.Weight;

                Normalizer = Math.Sqrt(1.0 / (fRoundedIdiosyncraticWeight * fRoundedIdiosyncraticWeight + sumSquares));
                fRenormalize = false;
            }

            // Solving the distribution function F(r) yields a constant term Z_shift such that r = N((Z + Z_shift)/a)
            Z_shift = Math.Sqrt(1 + Shape * Shape) * CalcUtils.N_inv(fPriceFactor.Rate);
        }

        /// <summary>
        /// Returns the vector of recovery rates at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (t <= 0.0)
            {
                vout.Assign(fPriceFactor.Rate);
                return;
            }

            // The recovery rate is modelled as having distribution function:
            //     F(r) = N(a.N_inv(r) - sqrt(1 + a^2).N_inv(r_mean))
            // This distribution was suggested in the paper "Extension of Spot Recovery Model for Gaussian Copula" by Hui Li, 2009.
            // It is similar to the beta distribution.
            // The N(0,1) variable Z is derived from the marginal distribution of the joint Wiener process; the price factor
            // recovery rate is interpreted as the mean of the distribution.
            using (var cache = Vector.CacheLike(vout))
            {
                Vector Z = cache.Get();
                Vector X = cache.Get();
                if (Independent != null)
                {
                    Independent.DriverValue(Z, t, t);
                    Z.MultiplyBy(fRoundedIdiosyncraticWeight);
                }
                else
                    Z.Clear();

                for (int j = 0; j < Processes.Count; ++j)
                {
                    Processes[j].DriverValue(X, t, t);
                    X.MultiplyBy(fRoundedWeights[j].Weight);
                    Z.Add(X);
                }
                Z.Assign((Z + Z_shift / Normalizer) * (Normalizer / Shape));
                vout.AssignCdfNorm(Z);
            }
        }
    }
}