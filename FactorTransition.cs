/// <author>
/// Philip Koop
/// </author>
/// <owner>
/// Philip Koop, Alastair Wilkins
/// </owner>
/// <summary>
/// Price models based based on ratings transitions. 
/// </summary>
using System;

using SunGard.Adaptiv.Analytics.Framework;

namespace SunGard.Adaptiv.Analytics.Models
{
    /// <summary>
    /// Simulate survival probability by rating state.
    /// </summary>
    /// <remarks>
    /// Hazard curves are associated with
    /// combinations of geographical location, industry sector, and rating. Every
    /// obligor must be assigned to a sub-pool identified by one of these combinations.
    /// Only rating is stochastic in the model; there is therefore no need to explicitly
    /// distinguish between the geographical and the sectoral components of these sub-pools.
    /// </remarks>
    [Serializable,
    System.ComponentModel.DisplayName("Transition Survival Probability Model")]
    public class TransitionSurvivalProbModel : SurvivalProbModel
    {
        [NonSerialized]
        protected CreditRating fRating = null;
        [NonSerialized]
        protected SubpoolSurvivalProb fSubpoolSP = null;

        /// <summary>
        /// Constructor.
        /// </summary>
        public TransitionSurvivalProbModel()
        {
            Sub_Pool       = string.Empty;
            Always_Generic = YesNo.Yes;
        }

        [TriggerRebuildFactorsAttribute]
        public string Sub_Pool
        {
            get; set;
        }

        /// <summary>
        /// If Yes, generic pool survival probabilities are always used at simulation times after zero. If No, the
        /// original price factor survival probability is used until the first transition.
        /// </summary>
        public YesNo Always_Generic
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (TransitionSurvivalProbModel)to;

            // Properties
            obj.Sub_Pool = this.Sub_Pool;
            obj.Always_Generic = this.Always_Generic;

            // Fields
        }

        /// <summary>
        /// This model depends on the credit rating and the sub-pool survival probabilities.
        /// </summary>
        public override void RegisterDependent(PriceFactorList factors)
        {
            factors.Register<CreditRating>(fID);
            factors.Register<SubpoolSurvivalProb>(Sub_Pool);
        }

        /// <summary>
        /// Return the vector of survival probablities from t to u.
        /// </summary>
        /// <remarks>
        /// The survival probability is zero if default has occurred on or before t. The obligor-specific
        /// hazard curve is used until a rating transition occurs, or for all t > 0 if Always_Generic is Yes;
        /// thereafter, the hazard curve common to the rating/sub-pool combination is used.
        /// </remarks>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (u <= t)
            {
                vout.Assign(1.0);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector rating = cache.Get();
                if (fRating.GetPriceModel() == null)
                    rating.Assign(fRating.Rating);
                else
                    (fRating.GetPriceModel() as CreditRatingModel).GetValue(rating, t); // Call the rating price model directly so as not to double-count the time shift: t has already been shifted

                fSubpoolSP.GetValue(vout, t - fParent.fTimeShift, u - fParent.fTimeShift, rating);
                if (Always_Generic == YesNo.No || t == 0)
                {
                    Vector firstTransitionTimes = cache.Get();
                    fRating.FirstTransitionTime(firstTransitionTimes);

                    Vector originalValue  = cache.Get(VectorMath.Exp(-fPriceFactor.GetVectorCurve()[u - t]));
                    vout.AssignConditional(firstTransitionTimes > t, originalValue, vout);
                }
            }
        }

        /// <summary>
        /// Fetch dependent price factors.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            fRating    = factors.Get<CreditRating>(fID);
            fSubpoolSP = factors.Get<SubpoolSurvivalProb>(Sub_Pool);
        }
    }

    /// <summary>
    /// Simulate interest rate by rating state.
    /// </summary>
    /// <remarks>
    /// Interest rate curves are associated with
    /// combinations of geographical location, industry sector, and rating. Every
    /// obligor must be assigned to a sub-pool identified by one of these combinations.
    /// Only rating is stochastic in the model; there is therefore no need to explicitly
    /// distinguish between the geographical and the sectoral components of these sub-pools.
    /// </remarks>
    [Serializable,
    System.ComponentModel.DisplayName("Transition Interest Rate Model")]
    public class TransitionInterestRateModel : InterestRateModel
    {
        protected CreditRating fRating = null;
        protected SubpoolInterestRate fSubpoolIR = null;
        protected string fIssuer = string.Empty;

        /// <summary>
        /// Constructor.
        /// </summary>
        public TransitionInterestRateModel()
        {
            Sub_Pool       = string.Empty;
            Always_Generic = YesNo.Yes;
        }

        [TriggerRebuildFactorsAttribute]
        public string Sub_Pool
        {
            get; set;
        }

        [TriggerRebuildFactorsAttribute]
        public string Issuer
        {
            get { return fIssuer; } set { fIssuer = value; }
        }

        /// <summary>
        /// If Yes, generic pool survival probabilities are always used at simulation times after zero. If No, the
        /// original price factor survival probability is used until the first transition.
        /// </summary>
        public YesNo Always_Generic
        {
            get; set;
        }

        /// <inheritdoc />
        public override void CopyTo(IBaseFactor to)
        {
            base.CopyTo(to);

            var obj = (TransitionInterestRateModel)to;

            // Properties
            obj.Sub_Pool = this.Sub_Pool;
            obj.Issuer = this.Issuer;
            obj.Always_Generic = this.Always_Generic;

            // Fields
            obj.fRating = this.fRating;
            obj.fSubpoolIR = this.fSubpoolIR;
        }

        /// <summary>
        /// This model depends on the credit rating and the sub-pool interest rates.
        /// </summary>
        public override void RegisterDependent(PriceFactorList factors)
        {
            factors.Register<CreditRating>(fIssuer);
            factors.Register<SubpoolInterestRate>(Sub_Pool);
        }

        /// <summary>
        /// Return the vector of discount factors from t to u.
        /// </summary>
        /// <remarks>
        /// The discount factor is zero if default has occurred on or before t. The obligor-specific
        /// IR curve is used until a rating transition occurs, or for all t > 0 if Always_Generic is Yes;
        /// thereafter, the IR curve common to the rating/sub-pool combination is used.
        /// </remarks>
        public override void GetValue(Vector vout, double t, double u)
        {
            if (u <= t)
            {
                vout.Assign(1.0);
                return;
            }

            using (var cache = Vector.CacheLike(vout))
            {
                Vector rating = cache.Get();
                if (fRating.GetPriceModel() == null)
                    rating.Assign(fRating.Rating);
                else
                    (fRating.GetPriceModel() as CreditRatingModel).GetValue(rating, t); // Call the rating price model directly so as not to double-count the time shift: t has already been shifted

                fSubpoolIR.GetValue(vout, t - fParent.fTimeShift, u - fParent.fTimeShift, rating);
                if (Always_Generic == YesNo.No || t == 0)
                {
                    Vector firstTransitionTimes = cache.Get();
                    fRating.FirstTransitionTime(firstTransitionTimes);

                    var curve = fPriceFactor.GetVectorCurve();
                    Vector originalValue  = cache.Get(VectorMath.Exp(curve[t] * t - curve[u] * u));
                    vout.AssignConditional(firstTransitionTimes > t, originalValue, vout);
                }
            }
        }

        /// <summary>
        /// Get vector of discount factors that deflate prices from t back to u using realized interest rates.
        /// </summary>
        public override void GetDeflator(Vector vout, double t, double u)
        {
            throw new NotImplementedException("GetDeflator is not implemented for the transition interest rate model.");
        }

        /// <summary>
        /// Fetch dependent price factors.
        /// </summary>
        public override void Prepare(PriceFactorList factors)
        {
            base.Prepare(factors);
            fRating    = factors.Get<CreditRating>(fIssuer);
            fSubpoolIR = factors.Get<SubpoolInterestRate>(Sub_Pool);
        }
    }
}