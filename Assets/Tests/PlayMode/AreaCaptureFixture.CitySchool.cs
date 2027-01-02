using System.Collections;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace BarPromenade.Tests.PlayMode
{
    public sealed partial class AreaCaptureFixture
    {
        [UnityTest, Timeout(180000)]
        [Explicit("Inspect school arrivals, recess, classes, free time and lights from the park.")]
        public IEnumerator CitySchoolDay()
        {
            GameSessionState.BeginNewGame();
            GameSessionState.PrepareHomeReturn();
            GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
            Assert.That(GameSessionState.TryStartGameTimeAt(451), Is.True);
            yield return SceneManager.LoadSceneAsync(SceneIds.City,LoadSceneMode.Single);
            var city = Object.FindAnyObjectByType<CityGameRoot>();
            Assert.That(city && city.IsInitialized,Is.True);
            var plan = CitySchoolPlan.ForLayout(city.Layout);
            Assert.That(plan,Is.Not.Null);
            var school = Object.FindAnyObjectByType<CitySchoolWorld>();
            Assert.That(school, Is.Not.Null);
            var crowd = city.AmbientPedestrians;
            Assert.That(city.Map.PointsOfInterest.Count(p => p.Kind == CityMapPointOfInterestKind.School),Is.EqualTo(1));
            Assert.That(CitySchoolSchedule.TeachingDay(5),Is.True);
            Assert.That(CitySchoolSchedule.TeachingDay(6) || CitySchoolSchedule.TeachingDay(7),Is.False);
            Assert.That(CitySchoolSchedule.CanPlay(8,552,0),Is.False);
            Assert.That(CitySchoolSchedule.CanPlay(6,552,0),Is.True);
            var camera = city.Camera;
            camera.GetComponent<PlayerCameraFollow>().enabled = false;
            city.Player.Motor.SetInputEnabled(false);
            city.PrepareBankArrival(plan.Street);
            city.Player.Motor.Teleport(plan.Street);
            foreach (var r in city.Player.GameObject.GetComponentsInChildren<Renderer>()) r.enabled = false;
            void Frame(string name,Vector3 eye, Vector3 target)
            {
                camera.transform.SetPositionAndRotation(eye,Quaternion.LookRotation(target-eye));
                camera.fieldOfView = 61;
                CaptureCurrentCamera(camera,"CitySchool",name,960,540);
            }
            void At(int minute) => GameSessionState.AdvanceGameTime(
                (float)(minute-GameSessionState.GameTimeOfDayMinutes)*GameTimeState.RealSecondsPerGameMinute);
            for(int i=0;i<14;i++) yield return null;
            Assert.That(AudioListener.volume,Is.Zero);
            Frame("school",plan.World(-5,16,1.75f),plan.World(0,-2,4));
            Frame("roof",plan.World(0,1,26),plan.World(0,0));
            Frame("rear",plan.World(0,-16,3.75f),plan.World(0,0,5));
            Frame("gym",plan.World(14,6,2),plan.World(0,0,4));
            Frame("side",plan.World(-14,6,2),plan.World(0,0,4));
            Debug.Log($"School {plan.Origin}, gate {plan.Street}, homes {crowd.SchoolHomes}, arriving {crowd.SchoolAttendance}");
            At(516);
            yield return null;
            Assert.That(crowd.SchoolAttendance,Is.Zero);
            At(605);
            for(int i=0;i<16;i++) yield return null;
            Frame("break",plan.World(.45f,7.62f,1.6f),plan.World(0,0,1.45f));
            Frame("entrance",plan.World(0,5,1.65f),plan.World(0,0,1.8f));
            Assert.That(school.ClassesLit,Is.True);
            Assert.That(crowd.SchoolHomes,Is.Positive);
            Assert.That(crowd.SchoolAttendance,Is.EqualTo(6));
            At(630);
            yield return null;
            Assert.That(crowd.SchoolAttendance,Is.Zero);
            GameSessionState.TrySetDebugWeather(WeatherKind.HeavyRain);
            city.Weather.ApplyCurrentWeather(true);
            At(725);
            for(int i=0;i<12;i++) yield return null;
            Frame("rain",plan.World(2,12,1.7f),plan.World(0,-2,3));
            Assert.That(crowd.SchoolAttendance,Is.Zero);
            GameSessionState.TrySetDebugWeather(WeatherKind.Clear);
            city.Weather.ApplyCurrentWeather(true);
            At(781);
            yield return null;
            Assert.That(crowd.SchoolAttendance,Is.Positive);
            At(1250);
            for(int i=0;i<10;i++) yield return null;
            Assert.That(crowd.SchoolAttendance,Is.Zero);
            Assert.That(school.ClassesLit,Is.False);
            Frame("night",plan.World(0,12,1.65f),plan.World(0,-2,3));
            Frame("lights",plan.World(-.35f,7.35f,1.65f),plan.World(0,0,1.65f));
            Assert.That(CityMapArtResources.TryGet(city.Map,out _,out _),Is.True);
        }
    }
}
