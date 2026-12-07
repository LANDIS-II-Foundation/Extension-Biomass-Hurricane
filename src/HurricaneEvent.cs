using Landis.Core;
using Landis.Library.UniversalCohorts;
using Landis.SpatialModeling;
using System;

namespace Landis.Extension.Hurricane
{
    public class HurricaneEvent : IDisturbance
    {
        public ActiveSite currentSite;
        //private static HurricaneEvent singleton;
        internal static WindSpeedGenerator WindSpeedGenerator { get; set; } = null;
        public static HurricaneWindMortalityTable WindMortalityTable { get; set; } = null;
        private static double BaseWindSpeed = 0.0; // Asymptotic minimum max wind speed of a storm. // FIXME VERSION 2
        public static double MinimumWSforDamage { get; set; }

        public static bool HurricaneRandomNumber { get; set; } = false;
        public int HurricaneNumber { get; set; }
        public double StudyAreaMaxWindspeed { get; set; }
        public double StudyAreaMinWindspeed { get; set; }
        public bool StudyAreaMortality { get; set; }
        public double LandfallMaxWindSpeed { get; private set; }
        public int CohortsKilled { get; set; }
        public double StormTrackHeading { get; private set; }
        public Point LandfallPoint { get; private set; }
        public Line StormTrackLine { get; private set; }
        public int ClosestExposureKey { get; }
        public double BiomassMortality { get; set; }

        private double stormTrackSlope; 
        private readonly double stormTrackPerpandicularSlope; 
        public double landfallDistanceFromCoastalCenterY = 0.0;
        public int AvailableCohorts;

        //---------------------------------------------------------------------

        static HurricaneEvent()
        {
        }
        //---------------------------------------------------------------------
        ExtensionType IDisturbance.Type
        {
            get
            {
                return PlugIn.ExtType;
            }
        }
        //---------------------------------------------------------------------

        ActiveSite IDisturbance.CurrentSite
        {
            get
            {
                return currentSite;
            }
        }

        public HurricaneEvent(int stormNumber)
        {
            this.HurricaneNumber = stormNumber;
            this.LandfallMaxWindSpeed = HurricaneEvent.WindSpeedGenerator.GetWindSpeed();
            if (HurricaneRandomNumber)
            {
                // Landfall
                PlugIn.HurricaneGeneratorNormal.Mu = 0.0;
                PlugIn.HurricaneGeneratorNormal.Sigma = PlugIn.LandFallSigmaKm * 1000.0;  // convert km to meters
                landfallDistanceFromCoastalCenterY = PlugIn.HurricaneGeneratorNormal.NextDouble();

                // Storm track
                PlugIn.HurricaneGeneratorNormal.Mu = PlugIn.StormDirectionMu;
                PlugIn.HurricaneGeneratorNormal.Sigma = PlugIn.StormDirectionSigma;
                this.StormTrackHeading = PlugIn.HurricaneGeneratorNormal.NextDouble();
            }
            else
            {
                // Landfall
                PlugIn.ModelCore.NormalDistribution.Mu = 0.0;
                PlugIn.ModelCore.NormalDistribution.Sigma = PlugIn.LandFallSigmaKm * 1000.0;  // convert km to meters
                landfallDistanceFromCoastalCenterY = PlugIn.ModelCore.NormalDistribution.NextDouble();

                // Storm track
                PlugIn.ModelCore.NormalDistribution.Mu = PlugIn.StormDirectionMu;
                PlugIn.ModelCore.NormalDistribution.Sigma = PlugIn.StormDirectionSigma;
                this.StormTrackHeading = PlugIn.ModelCore.NormalDistribution.NextDouble();
            }

            if (this.StormTrackHeading > 360)
                this.StormTrackHeading -= 360;

            // Find the closest exposure map key VERSION2
            int minimumDifference = 181;  // two degrees can't be absolutely more than 181 degree apart.
            foreach (int ExposureKey in PlugIn.WindExposures)
            {
                int degreeDifference = Math.Abs(Math.Abs(ExposureKey - (int)this.StormTrackHeading) - 360);
                if (degreeDifference > 180)
                    degreeDifference = Math.Abs(360 - degreeDifference);
                if (degreeDifference < minimumDifference)
                {
                    this.ClosestExposureKey = ExposureKey;
                    minimumDifference = degreeDifference;
                }
            }
            PlugIn.ModelCore.UI.WriteLine("Storm #{0}, LandFallSpeed={1:0.0}, StormHeading={2:0.0}, ClosestExposureKey={3}", this.HurricaneNumber, this.LandfallMaxWindSpeed, this.StormTrackHeading, this.ClosestExposureKey);

            this.stormTrackSlope = 1 / Math.Tan(this.StormTrackHeading * Math.PI / 180.0);
            this.stormTrackPerpandicularSlope = -1.0 / this.stormTrackSlope;

            double studyAreaHeightMeters = PlugIn.ModelCore.Landscape.Dimensions.Rows * PlugIn.ModelCore.CellLength;

            double landfallY = PlugIn.CoastalCenterY + landfallDistanceFromCoastalCenterY;
            this.LandfallPoint = PlugIn.CoastLine.GivenYGetPoint(landfallY);
            this.StormTrackLine = new Line(this.LandfallPoint, this.stormTrackSlope);
        }


    

    public static HurricaneEvent Initiate(int stormNumber)
    {
        HurricaneEvent hurricaneEvent = new HurricaneEvent(stormNumber);

            return hurricaneEvent;
    }

    

    public double GetMaxWindSpeedAtPoint(Point point)
        {
            (var distance, var offset) = this.GetDistanceAndOffset(point);

            double speed = this.ComputeMaxWindSpeed(distance, offset);

            return speed;
        }

        internal bool HurricaneDisturb()
        {
            SiteVars.BiomassMortality.ActiveSiteValues = 0;

            Dimensions dimensions = new Dimensions(PlugIn.ModelCore.Landscape.Rows, PlugIn.ModelCore.Landscape.Columns);
            int siteCohortsKilled = 0;
            SiteVars.WindSpeed.SiteValues = 0.0;
            this.StudyAreaMortality = true;
            double maximumWindSpeed = 0.0;

            foreach (ActiveSite site in PlugIn.ModelCore.Landscape.ActiveSites)
            {

                currentSite = site;
                SiteVars.WindSpeed[currentSite] = this.GetModifiedWindSpeed(site);

                double windSpeedReduction = CalculateWindReduction(site);
                //PlugIn.ModelCore.UI.WriteLine("   ModifiedMaxSpeed={0}, StandWindReduction = {1}", SiteVars.WindSpeed[currentSite], windSpeedReduction);

                SiteVars.WindSpeed[currentSite] *= (1.0 - windSpeedReduction);

                if (SiteVars.WindSpeed[currentSite] > maximumWindSpeed)
                    maximumWindSpeed = SiteVars.WindSpeed[currentSite];

            }

            if (maximumWindSpeed < HurricaneEvent.MinimumWSforDamage)
            {
                PlugIn.ModelCore.UI.WriteLine("   Hurricane Not Sufficient to Cause Damage:  MaxWS={0}, HurricaneMinWS={1}", maximumWindSpeed, HurricaneEvent.MinimumWSforDamage);
                this.StudyAreaMortality = false;
                return false;
            }


            foreach (ActiveSite site in PlugIn.ModelCore.Landscape.ActiveSites)
            {
                this.currentSite = site;
                siteCohortsKilled = Damage(this.currentSite);
            }


            double activeAreaMinWS = 999.0;
            double activeAreaMaxWS = 0.0;

            string path = MapNames.ReplaceTemplateVars(@"Hurricane\wind-speeds-{timestep}-{stormNumber}.tif", PlugIn.ModelCore.CurrentTime, HurricaneNumber);
            IOutputRaster<BytePixel> outputRaster = null;
            using (outputRaster = PlugIn.ModelCore.CreateRaster<BytePixel>(path, dimensions))
            {
                BytePixel pixel = outputRaster.BufferPixel;
                foreach(Site site in PlugIn.ModelCore.Landscape.AllSites)
                {
                    double windspeed = SiteVars.WindSpeed[site];
                    pixel.MapCode.Value = (byte)windspeed;
                    if (site.IsActive)
                    {
                        if (windspeed < activeAreaMinWS) activeAreaMinWS = windspeed;
                        if (windspeed > activeAreaMaxWS) activeAreaMaxWS = windspeed;
                    }
                    outputRaster.WriteBufferPixel();
                }
            }
            this.StudyAreaMinWindspeed = activeAreaMinWS;
            this.StudyAreaMaxWindspeed = activeAreaMaxWS;
            //PlugIn.ModelCore.UI.WriteLine("   Hurricane Caused Damage:  AreaMaxWS={0}, AreaMinWS={1}", activeAreaMaxWS, activeAreaMinWS);
            return true;

        }

        // The purpose of this function is to allow stand structure to influence wind speed.
        // The site's age richness selects the table row with the smallest RangeMaximum at or above it;
        // above every RangeMaximum, the row with the largest one applies.
        // Returns the fraction of wind speed removed (0 = no reduction).
        public double CalculateWindReduction(Site site)
        {
            if (PlugIn.WindSpeedFractionReduction == null || PlugIn.WindSpeedFractionReduction.Count == 0)
                return 0.0;
            double ageRichness = GetAgeRichness(site);
            IWindSpeedModificationTable bin = null;     // smallest RangeMaximum >= ageRichness
            IWindSpeedModificationTable topBin = null;  // largest RangeMaximum

            foreach (IWindSpeedModificationTable wsr in PlugIn.WindSpeedFractionReduction)
            {
                if (wsr.RangeMaximum >= ageRichness && (bin == null || wsr.RangeMaximum < bin.RangeMaximum))
                    bin = wsr;
                if (topBin == null || wsr.RangeMaximum > topBin.RangeMaximum)
                    topBin = wsr;
            }

            double reduceFraction = (bin ?? topBin).FractionWindReduction;
            return reduceFraction;
        }

        // Number of distinct cohort ages on the site, as Output Cohort Statistics computes RICH.
        private static int GetAgeRichness(Site site)
        {
            if (SiteVars.Cohorts[site] == null)
                return 0;
            var ages = new System.Collections.Generic.HashSet<int>();
            foreach (ISpeciesCohorts speciesCohorts in SiteVars.Cohorts[site])
                foreach (ICohort cohort in speciesCohorts)
                    ages.Add(cohort.Data.Age);
            return ages.Count;
        }


        double IDisturbance.ReduceOrKillMarkedCohort(ICohort cohort)
        {

            this.AvailableCohorts++;

            //bool killCohort = false;
            var windSpeed = SiteVars.WindSpeed[this.currentSite];
            var name = cohort.Species.Name;
            var age = cohort.Data.Age;

            var deathLiklihood = HurricaneEvent.WindMortalityTable.GetMortalityProbability(cohort.Species.Name, cohort.Data.Age, windSpeed);

            var randomVar = HurricaneRandomNumber
                ? PlugIn.HurricaneGeneratorMortality.NextDouble()
                : PlugIn.ModelCore.GenerateUniform();

            if (randomVar <= deathLiklihood)
            {
                double cohortBiomass = cohort.Data.Biomass / Math.Pow((double) PlugIn.ModelCore.CellLength, 2.0) * 1000; // convert from g m-2 to Mg
                this.CohortsKilled++;
                this.BiomassMortality += cohortBiomass;  
                SiteVars.BiomassMortality[this.currentSite] += (int) cohortBiomass;
                //PlugIn.ModelCore.UI.WriteLine("   Hurricane Mortality:  {0}:{1}, Wind={2}, Pmort={3}, random={4}, spp={5}", name, age, windSpeed, deathLiklihood, randomVar, cohort.Species.Name);
                return 1.0; // indicates total mortality
            }

            return 0.0;  // no mortality

        }

        public double GetModifiedWindSpeed(Site site)  // VERSION2
        {
            //Site site = PlugIn.ModelCore.Landscape.GetSite(new Location(row, column));
            Point pt = Point.siteIndexToCoordinates(site.Location.Column, site.Location.Row);
            double initial_max_speed = this.GetMaxWindSpeedAtPoint(pt);
            double modified_max_speed = 0.0;
            //double final_max_speed = 0.0;

            if (site.IsActive)
            {
                modified_max_speed = initial_max_speed * CalculateWindSpeedReduction(SiteVars.WindExposure[site][this.ClosestExposureKey]); //VERISION 2

                //PlugIn.ModelCore.UI.WriteLine("   PointMaxSpeed={0}, ModifiedMaxSpeed={1}", initial_max_speed, modified_max_speed);
            }
            return modified_max_speed;
        }

        private double CalculateWindSpeedReduction(int exposureIndex)
        {
            switch (exposureIndex)
            {
                case 1:
                    return 0.1;
                case 2:
                    return 0.2;
                case 3:
                    return 0.3;
                case 4:
                    return 0.4;
                case 5:
                    return 0.5;
                case 6:
                    return 0.6;
                case 7:
                    return 0.7;
                case 8:
                    return 0.8;
                case 9:
                    return 0.9;

                default:
                    break;
            }
            return 1.0;
        }

        private int Damage(ActiveSite site)
        {
            int previousCohortsKilled = this.CohortsKilled;
            if (SiteVars.Cohorts[site] != null)
            SiteVars.Cohorts[site].ReduceOrKillCohorts(this);
            return this.CohortsKilled - previousCohortsKilled;
        }

        public (double, double) GetDistanceAndOffset(Point pt)
        {
            double landfallPtDx = this.LandfallPoint.X;
            double landfallPtDy = this.LandfallPoint.Y - this.StormTrackLine.yIntercept;
            double landfallDistanceToIntercept =
                Math.Sqrt(landfallPtDx * landfallPtDx + landfallPtDy * landfallPtDy);

            (double nearPtDistYintercept, double offset) = this.StormTrackLine.GetDistanceAndOffset(pt);
            double distNearPtToLandfall = landfallDistanceToIntercept - nearPtDistYintercept;

            return (distNearPtToLandfall, offset);
        }

        /// <summary>
        /// Equation for the second derivitive of the hyperbola.
        /// </summary>
        /// <returns></returns>
        private double secondDerivHyperobla(double x, double a, double b)
        {
            double a2 = Math.Pow(a, 2);
            double x2 = Math.Pow(x, 2);
            double y = b / ((a2 + x2) * Math.Sqrt(1.0 + (x2 / a2)));

            return y;
        }

        /// <summary>
        /// Field equation of maximum wind speed by returning a speed when given a distance
        /// down the track (x) and the distance lateral to the track (offset).
        /// The model is implemented as 
        /// </summary>
        /// <param name="x">Distance down the storm track from landfall (meters).</param>
        /// <param name="offset">Signed perpandicular distance from the track to the point
        /// of interest. (meters)</param>
        /// <param name="PeakSpeed">Wind speed at landfall</param>
        /// <param name="a">From hyperbola a; 2 * the inflection point distance. 
        /// Unit is kilometers, then the value is adjusted to be in meters. </param>
        /// <returns>Maximum wind speed at the given point.</returns>
        public double ComputeMaxWindSpeed(double x, double offset, double a = 360.0)
        {
            double PeakSpeed = this.LandfallMaxWindSpeed;
            double baseSpeed = HurricaneEvent.BaseWindSpeed;
            double Pb = PeakSpeed - baseSpeed;
            a *= 1000.0;  // convert to meters
            double b = Pb * a * a;

            double speedAtOffset0 = this.secondDerivHyperobla(x: x, a: a, b: b) + baseSpeed;
            //PlugIn.ModelCore.UI.WriteLine("   Speed at Offset 0 (along central path) = {0}", speedAtOffset0);

            /* Bookmark: Adjust 'a' for side winds */
            if (offset > 0.0)
                a *= 0.667;
            else
                a *= 0.45;

            Pb = speedAtOffset0 - baseSpeed;
            b = Pb * a * a;

            double speedAtOffset_final = this.secondDerivHyperobla(x: offset, a: a, b: b) + baseSpeed;

            //PlugIn.ModelCore.UI.WriteLine("   Speed at Final Offset (perpendicular to central path) = {0}", speedAtOffset_final);
            return speedAtOffset_final;
        }

    }

    //---------------------------------------------------------------------
    /// <summary>
    /// Generate random wind speeds on a log-normal distribution, mu=0, sigma=0.4.
    /// The consuming code instantiates with minimum value, which is projected to 0,
    /// the requested mode value, and the maximum value.
    /// Maximum value is enforced by getting another number if the generated one
    /// is too high.
    /// </summary>
    public class WindSpeedGenerator
    {
        private double minSpeed { get; set; }
        private double modeSpeed { get; set; }
        private double maxSpeed { get; set; }
        private double sigma { get; set; }
        private double mu { get; set; }
        private double adjustFactor { get; set; }

        private double mode
        {
            get { return Math.Exp(this.mu - this.sigma * this.sigma); }
        }

        public WindSpeedGenerator(double minSpeed, double modeSpeed, double maxSpeed)
        {
            this.minSpeed = minSpeed;
            this.modeSpeed = modeSpeed;
            this.maxSpeed = maxSpeed;
            this.sigma = 0.4;  // Hard-coded for now.
            this.mu = 0.0;     // Hard-coded for now.
            this.adjustFactor = (this.modeSpeed - minSpeed) / this.mode;
        }

        public double GetWindSpeed()
        {
            if(PlugIn.ModelCore == null)
                return this.modeSpeed;

            // With a hurricane seed, draw only from the hurricane's own generator, so the
            // core's random sequence (and every other extension's draws) is left unchanged.
            var distribution = HurricaneEvent.HurricaneRandomNumber
                ? PlugIn.HurricaneGeneratorLogNormal
                : PlugIn.ModelCore.LognormalDistribution;
            distribution.Mu = this.mu;
            distribution.Sigma = this.sigma;
            bool keepComputing = true;

            while(keepComputing)
            {
                double trialValue = distribution.NextDouble();

                trialValue = Math.Round((this.adjustFactor * trialValue)) + this.minSpeed;
                if(trialValue <= this.maxSpeed)
                    return trialValue;
            }
            return -1.0;
        }
    }
    //public double GetWindSpeed(int column, int row)
    //{
    //    Site site = PlugIn.ModelCore.Landscape.GetSite(new Location(row, column));
    //    Point pt = Point.siteIndexToCoordinates(column, row); //this.ContinentalGrid.siteIndexToCoordinates(column, row);
    //    double max_speed = this.GetMaxWindSpeedAtPoint(pt);

    //    return max_speed;
    //}
    /*      *   /
    private void testWindGenerationDistribution()
    {
        var testThing = new List<double>();
        foreach(var i in Enumerable.Range(0, 10000))
            testThing.Add(this.windSpeedGenerator.getWindSpeed());
        double av = testThing.Average();
        Dictionary<double, int> bins = new Dictionary<double, int>();
        foreach(var val in testThing)
        {
            if(bins.ContainsKey(val))
                bins[val]++;
            else
                bins[val] = 1;
        }
        var keys = bins.Keys.ToList();
        keys.Sort();
        var sortedBins = new Dictionary<double, int>();
        foreach(var val in keys)
            sortedBins[val] = bins[val];
        bins = null;
    } /* */
}
