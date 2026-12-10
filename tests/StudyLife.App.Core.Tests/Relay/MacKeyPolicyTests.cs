using System.Formats.Asn1;
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Core.Tests.Relay;

/// <summary>The macOS key policy and the reading of the attestation object it stands on.</summary>
public class MacKeyPolicyTests
{
    private static readonly string Oid = MacKeyPolicy.AclBlobOid;

    private static byte[] WithBlob(byte[] value) => AttestationBuilder.Object(AttestationBuilder.Leaf((Oid, value)));

    [Fact]
    public void TheOidAndTheConstant_AreApples()
    {
        Assert.Equal("1.2.840.113635.100.8.6", MacKeyPolicy.AclBlobOid);
        Assert.Equal(
            "MEAMAjExMDowCQwCb2uhAwEB/zAJDAJvYaEDAQH/MAsMBG9kZWyhAwEB/zAVDARvc2duoAYMBHJzZWMwBaYDAgEB",
            MacKeyPolicy.ExpectedBlobBase64);
        Assert.Equal(66, AttestationBuilder.AppleBlob.Length);
    }

    [Fact]
    public void TheExtensionOnceWithApplesConstant_Satisfies()
    {
        Assert.True(MacKeyPolicy.Satisfied(AttestationBuilder.Passing()));
    }

    [Fact]
    public void AnAttestationWithoutTheExtension_DoesNotSatisfy()
    {
        Assert.False(MacKeyPolicy.Satisfied(AttestationBuilder.Object(AttestationBuilder.Leaf())));
    }

    [Fact]
    public void TheNonceExtensionAlone_DoesNotSatisfy()
    {
        var nonce = AttestationBuilder.Leaf(("1.2.840.113635.100.8.2", AttestationBuilder.ExtensionValue(AttestationBuilder.AppleBlob)));

        Assert.False(MacKeyPolicy.Satisfied(AttestationBuilder.Object(nonce)));
    }

    [Fact]
    public void AnotherValue_DoesNotSatisfy()
    {
        var other = (byte[])AttestationBuilder.AppleBlob.Clone();
        other[^1] ^= 0x01;

        Assert.False(MacKeyPolicy.Satisfied(WithBlob(AttestationBuilder.ExtensionValue(other))));
        Assert.False(MacKeyPolicy.Satisfied(WithBlob(AttestationBuilder.ExtensionValue(AttestationBuilder.AppleBlob[..^1]))));
        Assert.False(MacKeyPolicy.Satisfied(WithBlob(AttestationBuilder.ExtensionValue([.. AttestationBuilder.AppleBlob, 0]))));
        Assert.False(MacKeyPolicy.Satisfied(WithBlob(AttestationBuilder.ExtensionValue([]))));
    }

    [Fact]
    public void TheExtensionTwice_DoesNotSatisfy()
    {
        var value = AttestationBuilder.ExtensionValue(AttestationBuilder.AppleBlob);
        var certificate = AttestationBuilder.LeafWithTheExtensionTwice(Oid, value);

        Assert.False(MacKeyPolicy.Satisfied(AttestationBuilder.Object(certificate)));
    }

    [Fact]
    public void TheExtensionOfAnotherCertificate_DoesNotCount()
    {
        // Only the leaf (the first certificate) is looked at.
        var withBlob = AttestationBuilder.Leaf((Oid, AttestationBuilder.ExtensionValue(AttestationBuilder.AppleBlob)));
        var attestation = AttestationBuilder.Object("apple-appattest", AttestationBuilder.AuthData(), [AttestationBuilder.Leaf(), withBlob]);

        Assert.False(MacKeyPolicy.Satisfied(attestation));
    }

    private const string RealExtensionValueHex =
        "3046a344044230400c023131303a30090c026f6ba1030101ff30090c026f61a1030101ff300b0c046f64656ca1030101ff30150c046f73676ea0060c04727365633005a603020101";

    [Fact]
    public void TheValueOfARealMacAttestation_IsApplesConstantInTheExpectedLayout()
    {
        var value = Convert.FromHexString(RealExtensionValueHex);

        Assert.Equal(value, AttestationBuilder.ExtensionValue(AttestationBuilder.AppleBlob));
        Assert.True(MacKeyPolicy.Satisfied(WithBlob(value)));
    }

    [Fact]
    public void TheRealValueWithAMutation_DoesNotSatisfy()
    {
        var real = Convert.FromHexString(RealExtensionValueHex);
        var blob = AttestationBuilder.AppleBlob;
        byte[] Wrap(Func<AsnWriter, Action> body)
        {
            var writer = new AsnWriter(AsnEncodingRules.DER);
            using (writer.PushSequence())
                body(writer)();
            return writer.Encode();
        }

        var missingTag = Wrap(w => () => w.WriteOctetString(blob));
        var wrongTag = Wrap(w => () => { using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 2))) w.WriteOctetString(blob); });
        var universalSequence = Wrap(w => () => { using (w.PushSequence()) w.WriteOctetString(blob); });
        var extraInside = Wrap(w => () => { using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 3))) { w.WriteOctetString(blob); w.WriteOctetString(blob); } });
        var extraOutside = Wrap(w => () =>
        {
            using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 3))) w.WriteOctetString(blob);
            w.WriteOctetString(blob);
        });
        var twoTagged = Wrap(w => () =>
        {
            using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 3))) w.WriteOctetString(blob);
            using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 3))) w.WriteOctetString(blob);
        });
        var notAnOctetString = Wrap(w => () => { using (w.PushSequence(new Asn1Tag(TagClass.ContextSpecific, 3))) w.WriteInteger(1); });
        var empty = Wrap(w => () => { });
        var flipped = (byte[])real.Clone();
        flipped[^1] ^= 0x01;

        foreach (var value in new[]
        {
            missingTag, wrongTag, universalSequence, extraInside, extraOutside, twoTagged, notAnOctetString, empty, flipped,
            [.. real, 0x00], real[..^1], real[1..],
        })
        {
            Assert.False(MacKeyPolicy.Satisfied(WithBlob(value)));
        }
    }

    [Fact]
    public void AValueThatIsNotTheExpectedDer_DoesNotSatisfy()
    {
        var blob = AttestationBuilder.AppleBlob;
        var sequenceWithTwo = new AsnWriter(AsnEncodingRules.DER);
        using (sequenceWithTwo.PushSequence())
        {
            sequenceWithTwo.WriteOctetString(blob);
            sequenceWithTwo.WriteOctetString(blob);
        }
        var octetStringOnly = new AsnWriter(AsnEncodingRules.DER);
        octetStringOnly.WriteOctetString(blob);
        var sequenceOfInteger = new AsnWriter(AsnEncodingRules.DER);
        using (sequenceOfInteger.PushSequence())
            sequenceOfInteger.WriteInteger(1);

        Assert.False(MacKeyPolicy.Satisfied(WithBlob(sequenceWithTwo.Encode())));
        Assert.False(MacKeyPolicy.Satisfied(WithBlob(octetStringOnly.Encode())));
        Assert.False(MacKeyPolicy.Satisfied(WithBlob(sequenceOfInteger.Encode())));
        Assert.False(MacKeyPolicy.Satisfied(WithBlob([.. AttestationBuilder.ExtensionValue(blob), 0x00])));
        Assert.False(MacKeyPolicy.Satisfied(WithBlob(AttestationBuilder.ExtensionValue(blob)[..^1])));
        Assert.False(MacKeyPolicy.Satisfied(WithBlob(blob)));
    }

    [Theory]
    [InlineData(new byte[0])]
    [InlineData(new byte[] { 0x80 })]
    [InlineData(new byte[] { 0xA0 })]
    [InlineData(new byte[] { 0xBF, 0xFF })]
    [InlineData(new byte[] { 0x5A, 0xFF, 0xFF, 0xFF, 0xFF })]
    public void ABodyThatIsNoAttestationObject_DoesNotSatisfy_AndDoesNotThrow(byte[] bytes)
    {
        Assert.False(MacKeyPolicy.Satisfied(bytes));
    }

    [Fact]
    public void ACutOffObject_DoesNotSatisfy_AndDoesNotThrow()
    {
        var bytes = AttestationBuilder.Passing();

        Assert.False(MacKeyPolicy.Satisfied(bytes.AsSpan(0, bytes.Length - 40)));
    }

    [Fact]
    public void ACertificateThatIsNotDer_DoesNotSatisfy_AndDoesNotThrow()
    {
        var bytes = AttestationBuilder.Object("apple-appattest", AttestationBuilder.AuthData(), [[1, 2, 3]]);

        Assert.False(MacKeyPolicy.Satisfied(bytes));
    }

    [Fact]
    public void ThePolicy_IsAskedPerPlatform_OnlyTheMacChecks()
    {
        var withoutBlob = AttestationBuilder.Object(AttestationBuilder.Leaf());

        Assert.True(AttestationPolicy.Allows(RelayPlatform.Ios, withoutBlob));
        Assert.True(AttestationPolicy.Allows(RelayPlatform.Ios, [1, 2, 3]));
        Assert.False(AttestationPolicy.Allows(RelayPlatform.MacOs, withoutBlob));
        Assert.True(AttestationPolicy.Allows(RelayPlatform.MacOs, AttestationBuilder.Passing()));
        Assert.False(AttestationPolicy.Allows((RelayPlatform)99, AttestationBuilder.Passing()));
    }

    // ---- the attestation object ----

    [Fact]
    public void TheLeaf_IsTheFirstCertificate()
    {
        var first = AttestationBuilder.Leaf(("1.2.3.4", [0x05, 0x00]));
        var second = AttestationBuilder.Leaf();

        var leaf = AttestationObject.LeafCertificate(AttestationBuilder.Object("apple-appattest", AttestationBuilder.AuthData(), [first, second]));

        Assert.Equal(first, leaf);
    }

    [Fact]
    public void AnObjectWithoutACertificate_IsAFormatError()
    {
        Assert.Throws<FormatException>(() => AttestationObject.LeafCertificate(AttestationBuilder.Object("apple-appattest", AttestationBuilder.AuthData(), [])));
        Assert.Throws<FormatException>(() => AttestationObject.LeafCertificate([]));
        Assert.Throws<FormatException>(() => AttestationObject.LeafCertificate([0xA0]));
        Assert.Throws<FormatException>(() => AttestationObject.LeafCertificate([0x80]));
    }

    [Fact]
    public void AnObjectThatIsCutOff_IsAFormatError()
    {
        var bytes = AttestationBuilder.Passing();

        Assert.Throws<FormatException>(() => AttestationObject.LeafCertificate(bytes.AsSpan(0, bytes.Length - 40)));
    }
}
