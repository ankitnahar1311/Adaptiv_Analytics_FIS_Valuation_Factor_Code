/// <author>
/// Philip Koop
/// </author>
/// <owner>
/// Philip Koop, Andy Hudson
/// </owner>
/// <summary>
/// Price models to support the IRC calculation. 
/// </summary>
using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// The IRC asset process.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("IRC Asset Process")]
    public class IRCAssetProcess : RiskFactor
    {
        // This factor is stressed and evolved explicitly by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// Model ratings transitions by the crossings of a possibly time-varying boundary by a
    /// multi-factor Wiener process. The underlying transition probabilities are
    /// assumed stationary and Markov.
    /// </summary>
    [Serializable,
    System.ComponentModel.DisplayName("IRC Credit Rating Model")]
    public class IRCCreditRatingModel : CreditRatingModel, IIRCRatingModel
    {
        public const string SystemicSuffix = "SYS";
        public const string IdiosyncraticSuffix = "IDIO";

        [NonSerialized]
        protected CorrelatedNormal fSystemic = null;
        [NonSerialized]
        protected CorrelatedNormal fIndependent = null;
        protected IRCAssetProcess fAssetProcess = null;
        protected bool fPathGenerated = false;
        protected TransitionBoundaries fTransitions = null;
        protected double fRoundedSectorWeight = 0.0;
        protected Vector TransitionTimes = null;
        protected Vector DefaultTimes = null;

        /// <summary>
        /// Constructor.
        /// </summary>
        public IRCCreditRatingModel()
        {
            Sector         = string.Empty;
            Sector_Weight  = 0.0;
            Autoregression = 0.0;
            Significance_Threshold = CalcUtils.DefaultMinProcessWeight;

            fSystemic = null;
            fIndependent = null;
            fAssetProcess = null;
            fPathGenerated = false;
        }

        /// <summary>
        /// The name of the sector to which the obligor associated with the credit rating to
        /// be modeled belongs.
        /// </summary>
        public string Sector
        {
            get; set;
        }

        /// <summary>
        /// The loading factor on the systemic sector driver.
        /// </summary>
        public double Sector_Weight
        {
            get; set;
        }

        public double Significance_Threshold
        {
            get; set;
        }

        /// <summary>
        /// The autoregression correlation.
        /// </summary>
        public double Autoregression
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (IRCCreditRatingModel)to;

            // Properties
            obj.Sector = this.Sector;
            obj.Sector_Weight = this.Sector_Weight;
            obj.Significance_Threshold = this.Significance_Threshold;
            obj.Autoregression = this.Autoregression;

            // Fields
            obj.fAssetProcess = this.fAssetProcess;
            obj.fPathGenerated = this.fPathGenerated;
            obj.fTransitions = this.fTransitions;
            obj.fRoundedSectorWeight = this.fRoundedSectorWeight;
            obj.TransitionTimes = this.TransitionTimes;
            obj.DefaultTimes = this.DefaultTimes;
        }

        /// <summary>
        /// This model is dependent on transition probability data.
        /// </summary>
        /// <param name="factors"></param>
        public override void RegisterDependent(PriceFactorList factors)
        {
            factors.Register<TransitionBoundaries>(TransitionMatrixCode());
        }

        /// <summary>
        /// Validate the model properties.
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            if (Sector_Weight != 0.0 && string.IsNullOrEmpty(Sector))
                errors.Add(ErrorLevel.Error, "Sector identifier required for IRC Credit Rating Model.");

            if (Sector_Weight < 0.0 || Sector_Weight > 1.0)
                errors.Add(ErrorLevel.Error, "Sector weight must be in the range 0 to 1 for IRC Credit Rating Model.");

            if (Autoregression < 0.0 || Autoregression >= 1.0)
                errors.Add(ErrorLevel.Error, "Autoregression correlation must be at least zero and less than one for IRC Credit Rating Model.");

            MultiFactorModelHelper.ValidateMultiFactorWeights(errors, Sector_Weight, Significance_Threshold, GetKey());
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        /// <param name="riskFactors">Simulation risk factor list</param>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            double independentWeight;
            MultiFactorModelHelper.GetRoundedWeights(out fRoundedSectorWeight, out independentWeight, Sector_Weight, Significance_Threshold);

            string idStem = typeof(IRCAssetProcess).Name;
            if (fRoundedSectorWeight > 0.0)
            {
                string id = idStem + FactorID.CodeSeparator + Sector + FactorID.CodeSeparator + SystemicSuffix;
                fSystemic = riskFactors.RegisterCorrelatedNormal(id);
            }
            else
            {
                fSystemic = null;
            }

            if (independentWeight > 0.0)
            {
                string id = idStem + FactorID.CodeSeparator + fID.ToCode() + FactorID.CodeSeparator + IdiosyncraticSuffix;
                fIndependent = riskFactors.RegisterCorrelatedNormal(id, true, false);
            }
            else
            {
                fIndependent = null;
            }

            string processID = idStem + FactorID.CodeSeparator + fID.ToCode();
            fAssetProcess = riskFactors.RegisterFactor<IRCAssetProcess>(processID);
        }

        /// <inheritdoc />
        public override bool SupportsStratifiedScenarios()
        {
            return false;
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);

            if (fAssetProcess.AlreadyHasPath())
            {
                fPathGenerated = true;
                return;
            }

            fPathGenerated = false;
            PriceFactorList priceFactors = generator.PriceFactors;
            if (priceFactors.NumScenarios < 1)
                return;

            TimeGridIterator tgi = generator.TimeIterator();
            List<double> times = new List<double>();
            tgi.Reset();
            while (tgi.Next())
                times.Add(tgi.T);

            // The model cannot be applied unless there is at least one timestep
            if (times.Count < 2)
                return;

            VectorCurve systemicNormals = fSystemic == null ? null : fSystemic.Normals;
            VectorCurve independentNormals = fIndependent == null ? null : fIndependent.Normals;

            VectorCurve path = generator.InitialiseRiskFactorPath(fAssetProcess);

            fTransitions = priceFactors.Get<TransitionBoundaries>(TransitionMatrixCode());

            TransitionTimes = generator.DoubleCache.Get();
            TransitionTimes.Assign(CreditRating.TimeOfDefault.Never);
            DefaultTimes = generator.DoubleCache.Get();
            DefaultTimes.Assign(CreditRating.TimeOfDefault.Never);

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                double factor        = Math.Sqrt(1.0 - Autoregression * Autoregression);
                double epsilonWeight = Math.Sqrt(1.0 - fRoundedSectorWeight * fRoundedSectorWeight);
                Vector theta    = cache.Get(0.0);
                Vector oldTheta = cache.Get(0.0);
                Vector epsilon  = cache.Get(0.0);

                // The first asset process value is assumed to be zero; zero vector already appended there, so we skip it.
                int index = 0;
                tgi.Reset();
                tgi.Next();
                double oldT = 0.0;
                Vector oldState = cache.Get();
                fPriceFactor.GetValue(oldState, 0.0);
                Vector newState = cache.Get();
                Vector z = cache.Get();
                while (tgi.Next())
                {
                    if (generator.IsPathDependant)
                        ++index;

                    if (systemicNormals != null)
                        theta.Assign(systemicNormals.Y[index]);

                    if (!generator.IsPathDependant || index == 1)
                        theta.MultiplyBy(1.0 / factor);
                    else
                        theta.AddProduct(Autoregression, oldTheta);

                    if (independentNormals != null)
                        epsilon.Assign(independentNormals.Y[index]);

                    z.Assign(factor * fRoundedSectorWeight * theta + epsilonWeight * epsilon);
                    path.AppendVector(tgi.T, z);
                    fTransitions.Transition(newState, oldT, tgi.T, z, oldState);
                    TransitionTimes.AssignConditional(VectorMath.Abs(newState - oldState) > CalcUtils.TINY, VectorMath.Min(TransitionTimes, tgi.T), TransitionTimes); // TransitionTimes = newState != OldState  ? Min(TransitionTimes, newT) : TransitionTimes
                    DefaultTimes.AssignConditional((VectorMath.Abs(newState - oldState) > CalcUtils.TINY) * (VectorMath.Abs(newState - CreditRating.Default) < CalcUtils.TINY), VectorMath.Min(DefaultTimes, tgi.T), DefaultTimes); // DefaultTimes = newState != oldState && newState == CreditRating.Default ? Min(DefaultTimes, newT) : DefaultTimes

                    oldTheta.DestructiveAssign(theta);
                    oldT = tgi.T;
                    oldState = newState;
                }
            }

            fPathGenerated = true;
        }

        /// <summary>
        /// Returns the vector of credit ratings at time t
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            if (fPathGenerated && t > 0)
            {
                using (var cache = Vector.CacheLike(vout))
                {
                    Vector z      = cache.Get();
                    Vector rating = cache.Get(fPriceFactor.Rating);
                    fAssetProcess.Path().GetValue(z, t);
                    fTransitions.Transition(vout, 0.0, t, z, rating);
                }
            }
            else
            {
                vout.Assign((fPriceFactor as CreditRating).Rating);
            }
        }

        /// <summary>
        /// Return the vector of first transition times.
        /// </summary>
        /// <remarks>
        /// We have added support for transition times to this model as an expedient for FRTB. This concept is not well-defined for IRC and should not be used in that context.
        /// </remarks>
        public override void FirstTransitionTime(Vector vout)
        {
            if (TransitionTimes == null)
                vout.Assign(CreditRating.TimeOfDefault.Never);
            else
                vout.Assign(TransitionTimes);
        }

        /// <summary>
        /// Return the vector of default times.
        /// </summary>
        /// <remarks>
        /// We have added support for transition times to this model as an expedient for FRTB. This concept is not well-defined for IRC and should not be used in that context.
        /// </remarks>
        public override void DefaultTime(Vector vout)
        {
            if (DefaultTimes == null)
                vout.Assign(CreditRating.TimeOfDefault.Never);
            else
                vout.Assign(DefaultTimes);
        }

        /// <summary>
        /// Return the credit rating at time t conditioned on the given previous rating at t-dt.
        /// </summary>
        public void ConditionalRating(Vector vout, Vector fromRating, double t, double dt)
        {
            if (fPathGenerated && t > 0)
            {
                using (var cache = Vector.CacheLike(vout))
                {
                    Vector z = cache.Get();
                    fAssetProcess.Path().GetValue(z, t);
                    fTransitions.Transition(vout, 0.0, dt, z, fromRating);
                }
            }
            else
            {
                vout.Assign(((CreditRating)fPriceFactor).Rating);
            }
        }
    }

    /// <summary>
    /// The IRC recovery rate process.
    /// </summary>
    [Serializable, System.ComponentModel.DisplayName("IRC Recovery Rate Process")]
    public class IRCRecoveryProcess : RiskFactor
    {
        // This factor is stressed and evolved explicitly by the factor model, so does not support
        // Evolve, Stress, or DriverVol.
    }

    /// <summary>
    /// A recovery rate model purpose-built for the IRC calculation.
    /// </summary>
    /// <remarks>
    /// Recovery rates are modeled with a beta distribution constrained such that a + b = 1.
    /// Since the mean of the beta distribution is a/(a+b), this implies the mean is a.
    /// 
    /// For IRC, recovery rates as price factors are associated with deals rather than issuers;
    /// the ID of the price factor is associated with a deal, not an issuer. Each deal recovery
    /// rate may have its own mean and thus its own beta distribution. However, all deal
    /// recovery rates for a given obligor share the same risk factor process.
    /// </remarks>
    [Serializable,
    System.ComponentModel.DisplayName("IRC Recovery Rate Model")]
    public class IRCRecoveryRateModel : RecoveryRateModel
    {
        protected IRCRecoveryProcess fProcess;
        [NonSerialized]
        protected CorrelatedNormal fNormals = null;

        private string fIssuer;
        private double fAlpha;

        /// <summary>
        /// Constructor
        /// </summary>
        public IRCRecoveryRateModel()
        {
            fAlpha   = 0.4;
            fIssuer  = string.Empty;
            fProcess = null;
        }

        /// <summary>
        /// The name of the issuer associated with this recovery rate.
        /// </summary>
        public string Issuer
        {
            get { return fIssuer; } set { fIssuer = value; }
        }

        /// <summary>
        /// The alpha parameter for this beta distribution.
        /// </summary>
        public double Alpha
        {
            get { return fAlpha; }  set { if (value > 0.0) fAlpha = value; }
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (IRCRecoveryRateModel)to;

            // Properties
            obj.Issuer = this.Issuer;
            obj.Alpha = this.Alpha;

            // Fields
            obj.fProcess = this.fProcess;
        }

        /// <summary>
        /// Validate the parameters of the model. 
        /// </summary>
        public override void Validate(ErrorList errors)
        {
            base.Validate(errors);

            if(string.IsNullOrWhiteSpace(Issuer))
                errors.Add(ErrorLevel.Error, "Issuer not defined for Recovery Rate price factor.");
        }

        /// <summary>
        /// Attach risk factor processes to price model.
        /// </summary>
        public override void AttachProcesses(RiskFactorList riskFactors)
        {
            fNormals = riskFactors.RegisterCorrelatedNormal(Issuer);
            fProcess = riskFactors.RegisterFactor<IRCRecoveryProcess>(Issuer);
        }

        /// <inheritdoc />
        public override void GeneratePaths(ScenarioGenerator generator)
        {
            base.GeneratePaths(generator);

            PriceFactorList priceFactors = generator.PriceFactors;
            if (priceFactors.NumScenarios < 1)
                return;

            VectorCurve normals = fNormals.Normals;
            VectorCurve path = generator.InitialiseRiskFactorPath(fProcess);
            TimeGridIterator tgi = generator.TimeIterator();

            using (var cache = Vector.Cache(priceFactors.NumScenarios))
            {
                Vector recovery = cache.Get();

                tgi.Next();
                int index = 0;
                while (tgi.Next())
                {
                    if (generator.IsPathDependant)
                        ++index;

                    normals.GetValue(recovery, normals.X[index]);
                    recovery.AssignCdfNorm(recovery);
                    double beta = Alpha / Math.Max(CalcUtils.SMALL, fPriceFactor.Rate) - Alpha;
                    for (int scen = 0; scen < recovery.Count; ++scen)
                        recovery[scen] = CalcUtils.InverseBeta(recovery[scen], Alpha, beta);

                    recovery.PostLoop();
                    path.AppendVector(tgi.T, recovery);
                }
            }
        }

        /// <summary>
        /// Returns the vector of recovery rates at time t.
        /// </summary>
        public override void GetValue(Vector vout, double t)
        {
            fProcess.Path().GetValue(vout, t);
        }
    }
}