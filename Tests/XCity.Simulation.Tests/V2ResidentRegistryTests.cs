using System.Collections.Generic;
using XCity.V2;
using Xunit;

namespace XCity.Tests
{
    public sealed class V2ResidentRegistryTests
    {
        [Theory]
        [InlineData(0, ResidentAgeGroup.Age0To2)]
        [InlineData(3, ResidentAgeGroup.Age3To5)]
        [InlineData(6, ResidentAgeGroup.Age6To11)]
        [InlineData(12, ResidentAgeGroup.Age12To17)]
        [InlineData(18, ResidentAgeGroup.Age18To24)]
        [InlineData(25, ResidentAgeGroup.Age25To44)]
        [InlineData(45, ResidentAgeGroup.Age45To64)]
        [InlineData(65, ResidentAgeGroup.Age65Plus)]
        public void BirthdaysChangeGroupAtExactBoundary(int age, ResidentAgeGroup group)
        {
            Assert.Equal(age, ResidentRegistryV2.AgeAt(-7, -7 + age * 30));
            Assert.Equal(group, ResidentRegistryV2.GroupAtAge(age));
        }

        [Fact]
        public void HouseholdsKeepIdentityThroughDisplacementAndRehousing()
        {
            var residents = new ResidentRegistryV2(145);
            var original = new EntityId(7, 1);
            var destination = new EntityId(7, 2);
            residents.AddResidents(original, new AgeGroups(1, 1, 0));
            Assert.True(residents.TryGetResident(2, out var child));
            Assert.Equal(1, child.CaregiverId);
            Assert.True(residents.TrySetHouseholdIncome(child.HouseholdId, 12));
            Assert.True(residents.TrySetAssignments(child.Id, new EntityId(4, 1), default));
            residents.Displace(original);
            residents.Displace(original);
            Assert.Equal(2, residents.Count);
            Assert.Equal(0, residents.HousedCount);
            Assert.True(residents.TryGetResident(child.Id, out var displaced));
            Assert.Equal(ResidentStatus.Displaced, displaced.Status);
            int budget = 4;
            Assert.Equal(0, residents.Rehouse(destination, 1, ref budget));
            Assert.Equal(2, residents.Rehouse(destination, 2, ref budget));
            var ids = new List<long>();
            residents.CopyResidentsAtHome(destination, ids);
            Assert.Equal(new long[] { 1, 2 }, ids);
            Assert.True(residents.TryGetResident(child.Id, out var moved));
            Assert.Equal(child.Name, moved.Name);
            Assert.Equal(child.AppearanceKey, moved.AppearanceKey);
            Assert.Equal(child.Gender, moved.Gender);
            Assert.Equal(child.BirthDay, moved.BirthDay);
            Assert.Equal(new EntityId(4, 1), moved.School);
            Assert.True(residents.TryGetHousehold(moved.HouseholdId, out var household));
            Assert.Equal(12, household.Income);
            Assert.Equal(destination, household.Home);
        }
    }
}
